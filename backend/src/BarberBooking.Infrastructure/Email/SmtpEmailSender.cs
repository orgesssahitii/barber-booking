using BarberBooking.Application.Common.Emails;
using MailKit;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;

namespace BarberBooking.Infrastructure.Email;

/// <summary>
/// Sends through an SMTP server with MailKit (System.Net.Mail.SmtpClient is marked obsolete for new code).
/// One connection per email: the volume is a few dozen a day, and a fresh connection never inherits a
/// broken state from the previous email.
/// </summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken = default)
    {
        var smtp = options.Value.Smtp;
        var message = BuildMessage(email);

        using var client = new SmtpClient { Timeout = smtp.TimeoutSeconds * 1000 };
        try
        {
            await client.ConnectAsync(smtp.Host, smtp.Port, smtp.Security, cancellationToken);
            if (!string.IsNullOrEmpty(smtp.Username))
                await client.AuthenticateAsync(smtp.Username, smtp.Password ?? "", cancellationToken);
            await client.SendAsync(new SendRequest(message), cancellationToken);
        }
        catch (SmtpCommandException exception) when ((int)exception.StatusCode >= 500 &&
            exception.ErrorCode is SmtpErrorCode.RecipientNotAccepted or SmtpErrorCode.SenderNotAccepted or SmtpErrorCode.MessageNotAccepted)
        {
            // 5xx = the server will never accept this email (unknown mailbox, rejected content): no retries.
            throw new PermanentEmailFailureException($"Rejected by the mail server: {exception.Message}", exception);
        }
        finally
        {
            if (client.IsConnected)
                await client.DisconnectAsync(quit: true, CancellationToken.None);
        }
    }

    private static MimeMessage BuildMessage(OutgoingEmail email)
    {
        if (!MailboxAddress.TryParse(email.ToAddress, out var to))
            throw new PermanentEmailFailureException($"Not a valid email address: '{email.ToAddress}'.");
        to.Name = email.ToName;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(email.FromName, email.FromAddress));
        message.To.Add(to);
        message.Subject = email.Subject;

        // Text + HTML (multipart/alternative): mail apps show the HTML, the text is there for the rest
        // (and spam filters prefer emails that have both).
        var body = new BodyBuilder { TextBody = email.TextBody, HtmlBody = email.HtmlBody };
        if (email.Attachment is { } attachment)
            body.Attachments.Add(attachment.FileName, attachment.Content, ContentType.Parse(attachment.ContentType));
        message.Body = body.ToMessageBody();

        return message;
    }
}
