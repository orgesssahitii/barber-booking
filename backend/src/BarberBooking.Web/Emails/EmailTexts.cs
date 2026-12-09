using BarberBooking.Web.Localization;

namespace BarberBooking.Web.Emails;

/// <summary>
/// Texts used in emails, one instance per language. A typed class instead of the website's .resx files:
/// emails are written outside the language of the current request (a reminder at 3 a.m., a confirmation
/// in the customer's language while staff use the other one), so the language is passed explicitly rather
/// than read from the thread's culture, and a missing translation is a compile error, not a blank line.
/// </summary>
public sealed class EmailTexts
{
    public required string Address { get; init; }
    public required string Phone { get; init; }
    public required string OpenInMaps { get; init; }
    public required string Website { get; init; }
    public required Func<string, string> Greeting { get; init; }
    public required Func<string, string> AutomaticFooter { get; init; }

    // Test email (Development)
    public required Func<string, string> TestSubject { get; init; }
    public required string TestIntro { get; init; }
    public required string TestLanguage { get; init; }
    public required string TestQueuedAt { get; init; }
    public required string TestSecretLink { get; init; }

    public static readonly EmailTexts Albanian = new()
    {
        Address = "Adresa",
        Phone = "Telefoni",
        OpenInMaps = "Hape në Google Maps",
        Website = "Faqja jonë",
        Greeting = name => $"Përshëndetje {name},",
        AutomaticFooter = shop => $"Ky email është dërguar automatikisht nga {shop}. Për çdo pyetje, na telefononi.",
        TestSubject = shop => $"Email provë nga {shop}",
        TestIntro = "Ky është një email provë. Nëse e lexoni këtë, dërgimi i emailave funksionon.",
        TestLanguage = "Gjuha",
        TestQueuedAt = "Shkruar më",
        TestSecretLink = "Lidhje me token (provë)"
    };

    public static readonly EmailTexts English = new()
    {
        Address = "Address",
        Phone = "Phone",
        OpenInMaps = "Open in Google Maps",
        Website = "Our website",
        Greeting = name => $"Hi {name},",
        AutomaticFooter = shop => $"This email was sent automatically by {shop}. Questions? Give us a call.",
        TestSubject = shop => $"Test email from {shop}",
        TestIntro = "This is a test email. If you can read it, sending emails works.",
        TestLanguage = "Language",
        TestQueuedAt = "Written at",
        TestSecretLink = "Link with a token (test)"
    };

    public static EmailTexts For(SiteLanguage language) => language == SiteLanguage.English ? English : Albanian;
}
