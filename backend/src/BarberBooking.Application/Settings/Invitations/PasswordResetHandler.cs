using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BarberBooking.Application.Settings.Invitations;

/// <summary>The "choose a new password" email. ExpiresLocal: shop time.</summary>
public sealed record PasswordResetEmail(string StaffName, DateTimeOffset ExpiresLocal) : IEmailModel;

/// <summary>
/// "Forgot password?" on the login page. The caller always shows the same answer ("if this email belongs to an
/// account, we sent a link"), whatever happens here, so the page never tells anyone which emails have accounts.
/// Only an active staff member's login gets an email: a one-time link (same mechanism as the owner's invitation
/// links, hashed, single use) that works for 1 hour. At most one email per person every 5 minutes, so the form
/// cannot be used to flood someone's inbox (the page is also rate limited per IP address).
/// </summary>
public sealed class PasswordResetHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    IStaffLogins logins,
    IEmailOutbox outbox,
    TimeProvider clock,
    ILogger<PasswordResetHandler> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(5);

    public async Task RequestAsync(string? email, string language, CancellationToken cancellationToken = default)
    {
        email = email?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > 256 || !email.Contains('@'))
            return;

        var userId = await logins.FindByEmailAsync(email);
        if (userId is null)
        {
            logger.LogInformation("Password reset requested for an unknown email");
            return;
        }

        // Nobody is logged in: find the staff member across shops by their login, then work in their shop.
        var staff = await db.Staff.IgnoreQueryFilters([TenantFilter.Name])
            .SingleOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        if (staff is null || !staff.IsActive)
        {
            logger.LogInformation("Password reset refused for user {UserId}: no active staff member", userId);
            return;
        }
        currentShop.Use(staff.ShopId);

        var now = clock.GetUtcNow().UtcDateTime;
        var recent = await db.StaffInvitations.AnyAsync(i => i.StaffId == staff.Id
            && i.Purpose == StaffLinkPurpose.PasswordReset && i.CreatedUtc > now - MinimumInterval, cancellationToken);
        if (recent)
        {
            logger.LogInformation("Password reset for user {UserId} skipped: one was sent less than 5 minutes ago", userId);
            return;
        }

        var (link, token) = StaffInvitationsHandler.NewLink(staff, StaffLinkPurpose.PasswordReset, now, Lifetime, createdBy: null);
        db.StaffInvitations.Add(link);

        var timeZone = await db.Shops.Where(s => s.Id == staff.ShopId).Select(s => s.TimeZone).SingleAsync(cancellationToken);
        await outbox.QueueAsync(new EmailRequest(
            staff.ShopId, EmailKind.PasswordReset, $"staff:{staff.Id}:password-reset:{now:yyyyMMddHHmmssfff}",
            language == Bilingual.English ? Bilingual.English : Bilingual.Albanian, email, staff.DisplayName,
            new PasswordResetEmail(staff.DisplayName, ShopTime.ToLocal(link.ExpiresUtc, TimeZoneInfo.FindSystemTimeZoneById(timeZone))))
        {
            StaffId = staff.Id,
            Secret = token,
            ExpiresUtc = link.ExpiresUtc   // a link that no longer works is not worth sending
        }, cancellationToken);

        // One save: the link and its email exist together or not at all.
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Password reset email queued for user {UserId}", userId);
    }
}
