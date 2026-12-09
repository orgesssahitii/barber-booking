using BarberBooking.Application.Common.Emails;
using BarberBooking.Infrastructure;
using BarberBooking.Infrastructure.Email;
using BarberBooking.Web.Emails.Appointments;
using BarberBooking.Web.Emails.Owner;
using BarberBooking.Web.Emails.Staff;
using BarberBooking.Web.Emails.Test;
using BarberBooking.Web.Site;

namespace BarberBooking.Web.Emails;

public static class EmailServiceCollectionExtensions
{
    /// <summary>Email sending (Infrastructure) + templates and the outbox writer (here).</summary>
    public static IServiceCollection AddEmails(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmail(configuration);

        // Fail at startup, not at the first booking: links need a public address, sending needs a From address.
        services.AddOptions<EmailOptions>()
            .Validate(o => !o.SendingEnabled || o.FromAddress.Contains('@'),
                "Email:FromAddress is required while Email:SendingEnabled is true.")
            .ValidateOnStart();
        services.AddOptions<SiteOptions>()
            .Validate<Microsoft.Extensions.Options.IOptions<EmailOptions>>(
                (site, email) => EmailLinks.ResolveBaseUrl(email.Value, site) is not null,
                "Email:BaseUrl or Site:BaseUrl is required: links in emails need the site's public address.")
            .ValidateOnStart();

        services.AddSingleton<EmailLinks>();
        services.AddScoped<EmailRenderer>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();

        // One per kind of email.
        services.AddSingleton<IEmailTemplate, TestEmailTemplate>();
        services.AddSingleton<IEmailTemplate, BookingConfirmationTemplate>();
        services.AddSingleton<IEmailTemplate, AppointmentChangedTemplate>();
        services.AddSingleton<IEmailTemplate, AppointmentCancelledTemplate>();
        services.AddSingleton<IEmailTemplate, AppointmentReminderTemplate>();
        services.AddSingleton<IEmailTemplate, PasswordResetTemplate>();
        services.AddSingleton<IEmailTemplate, OwnerNewBookingTemplate>();

        // Reminders: scanned in the background together with sending (both off in integration tests).
        if (configuration.GetSection(EmailOptions.Section).GetValue(nameof(EmailOptions.SendingEnabled), defaultValue: true))
            services.AddHostedService<ReminderService>();

        return services;
    }
}
