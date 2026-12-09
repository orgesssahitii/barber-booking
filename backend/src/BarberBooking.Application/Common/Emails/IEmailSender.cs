namespace BarberBooking.Application.Common.Emails;

/// <summary>A ready email as it goes out: secrets filled in, nothing left to render.</summary>
public sealed record OutgoingEmail(
    string FromAddress,
    string FromName,
    string ToAddress,
    string? ToName,
    string Subject,
    string HtmlBody,
    string TextBody,
    EmailAttachment? Attachment);

/// <summary>
/// Delivers one email (SMTP in Infrastructure; a recording fake in tests). Throws on failure:
/// <see cref="PermanentEmailFailureException"/> when retrying cannot help, anything else = try again later.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken = default);
}

/// <summary>The mail server refused the email for good (e.g. the address does not exist): no retries.</summary>
public sealed class PermanentEmailFailureException(string message, Exception? innerException = null)
    : Exception(message, innerException);
