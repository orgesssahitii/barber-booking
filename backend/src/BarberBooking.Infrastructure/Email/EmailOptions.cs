using MailKit.Security;

namespace BarberBooking.Infrastructure.Email;

/// <summary>Settings for outgoing email ("Email" section in appsettings). The SMTP password comes from user secrets.</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>
    /// Runs the background jobs: the sender and the reminder scan. Off in integration tests, which run both
    /// themselves when they choose.
    /// </summary>
    public bool SendingEnabled { get; set; } = true;

    /// <summary>The address emails come from; the display name is the shop's name ("Olluri Hair").</summary>
    public string FromAddress { get; set; } = string.Empty;

    /// <summary>
    /// Start of every link in an email, e.g. "https://ollurihair.com". Empty = Site:BaseUrl. Links in emails
    /// never use the request's host name: a forged Host header would otherwise put an attacker's address into
    /// a set-password email ("password reset poisoning").
    /// </summary>
    public string? BaseUrl { get; set; }

    /// <summary>How often the sender looks for due emails.</summary>
    public int PollSeconds { get; set; } = 10;

    /// <summary>Emails claimed per round.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>How often due reminders are looked for (and queued).</summary>
    public int ReminderScanMinutes { get; set; } = 5;

    /// <summary>How long a claim lasts; after that another instance may take the email (the first one died).</summary>
    public int ClaimMinutes { get; set; } = 10;

    public SmtpOptions Smtp { get; set; } = new();
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 25;

    /// <summary>Auto (STARTTLS when the server offers it), StartTls, SslOnConnect or None (local test server only).</summary>
    public SecureSocketOptions Security { get; set; } = SecureSocketOptions.Auto;

    /// <summary>Empty = no login (local test server).</summary>
    public string? Username { get; set; }
    public string? Password { get; set; }

    public int TimeoutSeconds { get; set; } = 30;
}
