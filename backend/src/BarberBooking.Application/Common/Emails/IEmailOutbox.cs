using BarberBooking.Domain.Enums;

namespace BarberBooking.Application.Common.Emails;

/// <summary>
/// What an email says, without how it looks: a record per kind of email (e.g. a booking confirmation),
/// turned into subject + HTML + text by the matching template in Web.
/// </summary>
public interface IEmailModel;

/// <summary>An email to queue. <see cref="Secret"/>: see <see cref="IEmailOutbox"/>.</summary>
public sealed record EmailRequest(
    int ShopId,
    EmailKind Kind,
    string IdempotencyKey,
    string Language,
    string ToAddress,
    string? ToName,
    IEmailModel Model)
{
    public int? AppointmentId { get; init; }
    public int? StaffId { get; init; }

    /// <summary>Null = as soon as possible.</summary>
    public DateTime? SendAfterUtc { get; init; }

    /// <summary>Give up instead of sending after this time (e.g. a reminder after the appointment started).</summary>
    public DateTime? ExpiresUtc { get; init; }

    /// <summary>
    /// A token the email's links need (manage link, set-password link). Never stored in the bodies: templates
    /// write <see cref="EmailSecret.Placeholder"/> where it goes, the outbox stores the token encrypted.
    /// </summary>
    public string? Secret { get; init; }

    public EmailAttachment? Attachment { get; init; }
}

public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content);

public static class EmailSecret
{
    /// <summary>Stands for the secret in stored bodies; filled in by the sender just before sending.</summary>
    public const string Placeholder = "[[secret]]";
}

/// <summary>
/// The email outbox. QueueAsync renders the email and adds it to the current DbContext WITHOUT saving: the
/// caller's own SaveChanges writes it, in the same transaction as the change that caused it. If that change
/// rolls back, the email disappears with it; if it commits, the email is guaranteed to exist. A background
/// service sends it afterwards; nothing is ever sent from inside a request.
/// </summary>
public interface IEmailOutbox
{
    /// <summary>False when an email with the same idempotency key already exists (nothing queued).</summary>
    Task<bool> QueueAsync(EmailRequest request, CancellationToken cancellationToken = default);
}
