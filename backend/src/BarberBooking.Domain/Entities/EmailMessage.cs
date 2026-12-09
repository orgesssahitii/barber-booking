using BarberBooking.Domain.Enums;

namespace BarberBooking.Domain.Entities;

/// <summary>
/// One email in the outbox. Written in the same transaction as the change that causes it (a booking, a
/// cancellation...), so an email exists exactly when its change was committed; a background service sends
/// it later and records the outcome here. Never sent from inside a request.
/// </summary>
public class EmailMessage
{
    public long Id { get; set; }
    public int ShopId { get; set; }
    public EmailKind Kind { get; set; }

    /// <summary>
    /// Unique, e.g. "appointment:42:confirmation". The same event can never queue the same email twice,
    /// even if two app instances (or a retried job) try.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>"sq" or "en": the language the email was written in.</summary>
    public string Language { get; set; } = "sq";

    public string ToAddress { get; set; } = string.Empty;
    public string? ToName { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string HtmlBody { get; set; } = string.Empty;
    public string TextBody { get; set; } = string.Empty;

    /// <summary>
    /// A secret the bodies need (a set-password or manage token), encrypted with ASP.NET Core Data
    /// Protection. The bodies hold a placeholder instead; the sender decrypts and fills it in only in memory,
    /// just before sending, and clears this column once the email is sent or given up.
    /// </summary>
    public string? ProtectedSecret { get; set; }

    public string? AttachmentFileName { get; set; }
    public string? AttachmentContentType { get; set; }
    public byte[]? AttachmentContent { get; set; }

    /// <summary>What the email is about (no foreign keys: the outbox is a log and outlives its rows).</summary>
    public int? AppointmentId { get; set; }
    public int? StaffId { get; set; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>Not before this time: the first send, then each retry (backoff).</summary>
    public DateTime SendAfterUtc { get; set; }

    /// <summary>Pointless after this time (e.g. a reminder after the appointment): given up instead of sent.</summary>
    public DateTime? ExpiresUtc { get; set; }

    public DateTime? SentUtc { get; set; }

    /// <summary>Set when the sender stopped trying (too many failures, a permanent error or expired).</summary>
    public DateTime? GaveUpUtc { get; set; }

    public int Attempts { get; set; }
    public string? LastError { get; set; }

    /// <summary>
    /// A sender instance that is working on this row until this time (a lease). Another instance skips the
    /// row until then; if the first one crashed, the lease simply runs out and the row is picked up again.
    /// </summary>
    public DateTime? ClaimedUntilUtc { get; set; }
    public Guid? ClaimId { get; set; }
}
