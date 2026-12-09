using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Domain.Entities;
using BarberBooking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BarberBooking.Infrastructure.Email;

/// <summary>
/// Sends the emails that are due, one batch per call. Safe with several app instances at once:
///
/// 1. Claim: one UPDATE marks up to BatchSize due rows with this round's ClaimId and a lease
///    (ClaimedUntilUtc) and returns their Ids (OUTPUT). UPDLOCK + READPAST make a second instance running the
///    same statement skip rows the first one is claiming instead of waiting for them or taking them too.
/// 2. Send each claimed row and record the outcome right away (one save per email), only if the claim is
///    still ours.
///
/// A lease instead of a lock held for the whole round: no connection or transaction stays open while
/// talking to the mail server, and if an instance dies mid-round its rows become due again when the lease
/// runs out. Delivery is "at least once": a crash between "sent" and "recorded" sends that email again later,
/// which is better than losing it.
/// </summary>
public sealed class EmailOutboxProcessor(
    BarberBookingDbContext db,
    IEmailSender sender,
    EmailSecretProtector secrets,
    IOptions<EmailOptions> options,
    TimeProvider clock,
    ILogger<EmailOutboxProcessor> logger)
{
    /// <summary>Waits before retry 1, 2, 3, 4. A fifth failure gives up.</summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2)];

    public static int MaxAttempts => RetryDelays.Count + 1;

    private const int MaxErrorLength = 2000;

    /// <summary>Sends one batch. Returns how many emails were claimed (0 = nothing due).</summary>
    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var claimId = Guid.NewGuid();
        var claimedUntil = now.AddMinutes(settings.ClaimMinutes);

        var ids = await db.Database.SqlQuery<long>($"""
            WITH batch AS (
                SELECT TOP ({settings.BatchSize}) Id, ClaimId, ClaimedUntilUtc
                FROM EmailMessages WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE SentUtc IS NULL AND GaveUpUtc IS NULL AND SendAfterUtc <= {now}
                  AND (ClaimedUntilUtc IS NULL OR ClaimedUntilUtc < {now})
                ORDER BY SendAfterUtc, Id)
            UPDATE batch SET ClaimId = {claimId}, ClaimedUntilUtc = {claimedUntil}
            OUTPUT inserted.Id AS [Value]
            """).ToListAsync(cancellationToken);

        if (ids.Count == 0)
            return 0;

        // System work across shops: the tenant filter does not apply (no shop is logged in here).
        var messages = await db.EmailMessages
            .IgnoreQueryFilters([TenantFilter.Name])
            .Where(m => ids.Contains(m.Id) && m.ClaimId == claimId)
            .OrderBy(m => m.SendAfterUtc).ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

        var shopNames = await db.Shops
            .Where(s => messages.Select(m => m.ShopId).Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);

        foreach (var message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await SendOneAsync(message, shopNames.GetValueOrDefault(message.ShopId, ""), cancellationToken);
        }

        return ids.Count;
    }

    private async Task SendOneAsync(EmailMessage message, string shopName, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        if (message.ExpiresUtc is { } expires && expires <= now)
        {
            GiveUp(message, now, "Expired before it could be sent.");
            logger.LogWarning("Email {EmailId} ({Kind}) expired before it could be sent", message.Id, message.Kind);
            await SaveAsync(message, cancellationToken);
            return;
        }

        message.Attempts++;
        try
        {
            await sender.SendAsync(Compose(message, shopName), cancellationToken);

            message.SentUtc = clock.GetUtcNow().UtcDateTime;
            message.LastError = null;
            message.ProtectedSecret = null;   // no longer needed: the stored bodies only hold the placeholder
            ReleaseClaim(message);
            logger.LogInformation("Email {EmailId} ({Kind}) sent on attempt {Attempt}", message.Id, message.Kind, message.Attempts);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // App shutting down: this attempt does not count; the lease runs out and the email is sent later.
            message.Attempts--;
            throw;
        }
        catch (Exception exception)
        {
            var permanent = exception is PermanentEmailFailureException;
            message.LastError = Truncate($"{exception.GetType().Name}: {exception.Message}");

            if (permanent || message.Attempts >= MaxAttempts)
            {
                GiveUp(message, now, message.LastError);
                logger.LogError(exception,
                    "Email {EmailId} ({Kind}) to shop {ShopId} given up after {Attempts} attempt(s)",
                    message.Id, message.Kind, message.ShopId, message.Attempts);
            }
            else
            {
                message.SendAfterUtc = now + RetryDelays[message.Attempts - 1];
                ReleaseClaim(message);
                logger.LogWarning(exception,
                    "Email {EmailId} ({Kind}) failed on attempt {Attempt}; retrying at {RetryUtc:u}",
                    message.Id, message.Kind, message.Attempts, message.SendAfterUtc);
            }
        }

        await SaveAsync(message, cancellationToken);
    }

    private OutgoingEmail Compose(EmailMessage message, string shopName)
    {
        var html = message.HtmlBody;
        var text = message.TextBody;
        if (message.ProtectedSecret is not null)
        {
            string secret;
            try
            {
                secret = secrets.Unprotect(message.ProtectedSecret);
            }
            catch (Exception exception)
            {
                // The key ring changed (e.g. keys not persisted): this link can never be built again.
                throw new PermanentEmailFailureException("The email's link could not be decrypted.", exception);
            }

            html = html.Replace(EmailSecret.Placeholder, secret, StringComparison.Ordinal);
            text = text.Replace(EmailSecret.Placeholder, secret, StringComparison.Ordinal);
        }

        var attachment = message.AttachmentContent is null
            ? null
            : new EmailAttachment(message.AttachmentFileName ?? "attachment", message.AttachmentContentType ?? "application/octet-stream", message.AttachmentContent);

        return new OutgoingEmail(
            options.Value.FromAddress, shopName, message.ToAddress, message.ToName, message.Subject, html, text, attachment);
    }

    private static void GiveUp(EmailMessage message, DateTime now, string reason)
    {
        message.GaveUpUtc = now;
        message.LastError = Truncate(reason);
        message.ProtectedSecret = null;
        ReleaseClaim(message);
    }

    private static void ReleaseClaim(EmailMessage message)
    {
        message.ClaimId = null;
        message.ClaimedUntilUtc = null;
    }

    /// <summary>
    /// Saves the outcome only while the claim is still ours: if the lease ran out and another instance took
    /// the row meanwhile, its result wins.
    /// </summary>
    private async Task SaveAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var claimId = db.Entry(message).Property(m => m.ClaimId).OriginalValue;
        var updated = await db.EmailMessages
            .IgnoreQueryFilters([TenantFilter.Name])
            .Where(m => m.Id == message.Id && m.ClaimId == claimId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(m => m.Attempts, message.Attempts)
                .SetProperty(m => m.SentUtc, message.SentUtc)
                .SetProperty(m => m.GaveUpUtc, message.GaveUpUtc)
                .SetProperty(m => m.SendAfterUtc, message.SendAfterUtc)
                .SetProperty(m => m.LastError, message.LastError)
                .SetProperty(m => m.ProtectedSecret, message.ProtectedSecret)
                .SetProperty(m => m.ClaimId, message.ClaimId)
                .SetProperty(m => m.ClaimedUntilUtc, message.ClaimedUntilUtc),
                CancellationToken.None);   // the email went out (or failed): record it even while shutting down

        if (updated == 0)
            logger.LogWarning("Email {EmailId}: claim expired before the result was saved", message.Id);
    }

    private static string Truncate(string text) => text.Length <= MaxErrorLength ? text : text[..MaxErrorLength];
}
