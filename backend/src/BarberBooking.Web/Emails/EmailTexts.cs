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

    // Appointment details
    public required string Service { get; init; }
    public required string Staff { get; init; }
    public required string Date { get; init; }
    public required string Time { get; init; }
    public required string Price { get; init; }
    public required string ManageBooking { get; init; }
    public required Func<string, string> ChangeUntil { get; init; }
    public required string ChangeByPhone { get; init; }
    public required string CalendarAttached { get; init; }

    // Booking confirmation
    public required Func<string, string, string, string> ConfirmationSubject { get; init; }   // service, date, time
    public required string ConfirmationTitle { get; init; }
    public required string ConfirmationIntro { get; init; }

    // Changed
    public required Func<string, string, string> ChangedSubject { get; init; }   // date, time
    public required string ChangedTitle { get; init; }
    public required string ChangedIntroByCustomer { get; init; }
    public required Func<string, string> ChangedIntroByShop { get; init; }
    public required string ChangedByShopNote { get; init; }

    // Cancelled
    public required Func<string, string, string> CancelledSubject { get; init; }   // service, date
    public required string CancelledTitle { get; init; }
    public required string CancelledIntroByCustomer { get; init; }
    public required Func<string, string> CancelledIntroByShop { get; init; }
    public required string CancelledByShopNote { get; init; }
    public required string BookAgain { get; init; }

    // Reminder
    public required Func<string, string, string, string> ReminderSubject { get; init; }   // service, date, time
    public required string ReminderTitle { get; init; }
    public required string ReminderIntro { get; init; }

    // Password reset (staff)
    public required Func<string, string> ResetSubject { get; init; }
    public required string ResetTitle { get; init; }
    public required Func<string, string> ResetIntro { get; init; }
    public required string ResetButton { get; init; }
    public required Func<string, string> ResetExpiry { get; init; }
    public required string ResetIgnore { get; init; }

    // New online booking (to an owner who asked for it)
    public required Func<string, string, string, string> OwnerSubject { get; init; }   // customer, date, time
    public required string OwnerTitle { get; init; }
    public required string OwnerIntro { get; init; }
    public required string OwnerButton { get; init; }
    public required string OwnerSettingsNote { get; init; }
    public required string Customer { get; init; }
    public required string EmailLabel { get; init; }
    public required string Notes { get; init; }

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
        Service = "Shërbimi",
        Staff = "Me",
        Date = "Data",
        Time = "Ora",
        Price = "Çmimi",
        ManageBooking = "Menaxho rezervimin",
        ChangeUntil = deadline => $"Mund ta ndryshoni ose anuloni online deri {deadline}.",
        ChangeByPhone = "Për ndryshime, ju lutemi na telefononi.",
        CalendarAttached = "Skedari i bashkëngjitur e shton terminin në kalendarin tuaj.",
        ConfirmationSubject = (service, date, time) => $"Rezervimi u konfirmua: {service}, {date}, ora {time}",
        ConfirmationTitle = "Rezervimi juaj është konfirmuar",
        ConfirmationIntro = "Faleminderit! Ju presim në këtë termin:",
        ChangedSubject = (date, time) => $"Rezervimi u ndryshua: {date}, ora {time}",
        ChangedTitle = "Rezervimi juaj u ndryshua",
        ChangedIntroByCustomer = "Ndryshimi juaj u ruajt. Termini i ri:",
        ChangedIntroByShop = shop => $"{shop} e ndryshoi terminin tuaj. Termini i ri:",
        ChangedByShopNote = "Nëse koha e re nuk ju përshtatet, na telefononi.",
        CancelledSubject = (service, date) => $"Rezervimi u anulua: {service}, {date}",
        CancelledTitle = "Rezervimi juaj u anulua",
        CancelledIntroByCustomer = "Anulimi juaj u ruajt. Ky termin nuk vlen më:",
        CancelledIntroByShop = shop => $"Na vjen keq, {shop} duhej ta anulonte këtë termin:",
        CancelledByShopNote = "Na telefononi nëse doni të gjejmë një kohë tjetër.",
        BookAgain = "Rezervo përsëri",
        ReminderSubject = (service, date, time) => $"Kujtesë: {service}, {date}, ora {time}",
        ReminderTitle = "Ju presim së shpejti",
        ReminderIntro = "Një kujtesë e shkurtër për terminin tuaj:",
        ResetSubject = shop => $"Fjalëkalimi i ri për {shop}",
        ResetTitle = "Zgjidhni një fjalëkalim të ri",
        ResetIntro = shop => $"Dikush (me shumë gjasë ju) kërkoi një fjalëkalim të ri për panelin e stafit të {shop}.",
        ResetButton = "Zgjidh fjalëkalimin e ri",
        ResetExpiry = until => $"Lidhja vlen deri {until} dhe mund të përdoret vetëm një herë.",
        ResetIgnore = "Nëse nuk e keni kërkuar ju, mos bëni asgjë: fjalëkalimi juaj mbetet i njëjtë.",
        OwnerSubject = (customer, date, time) => $"Rezervim i ri online: {customer}, {date}, ora {time}",
        OwnerTitle = "Rezervim i ri online",
        OwnerIntro = "Sapo u bë një rezervim në faqen e internetit:",
        OwnerButton = "Hap në kalendar",
        OwnerSettingsNote = "Këto email-e i ndalni te Cilësimet → Orari dhe rregullat, në panelin e stafit.",
        Customer = "Klienti",
        EmailLabel = "Emaili",
        Notes = "Shënime",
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
        Service = "Service",
        Staff = "With",
        Date = "Date",
        Time = "Time",
        Price = "Price",
        ManageBooking = "Manage booking",
        ChangeUntil = deadline => $"You can change or cancel online until {deadline}.",
        ChangeByPhone = "To make changes, please give us a call.",
        CalendarAttached = "The attached file adds the appointment to your calendar.",
        ConfirmationSubject = (service, date, time) => $"Booking confirmed: {service}, {date} at {time}",
        ConfirmationTitle = "Your booking is confirmed",
        ConfirmationIntro = "Thank you! We look forward to seeing you:",
        ChangedSubject = (date, time) => $"Booking changed: {date} at {time}",
        ChangedTitle = "Your booking has changed",
        ChangedIntroByCustomer = "Your change has been saved. Your new appointment:",
        ChangedIntroByShop = shop => $"{shop} has changed your appointment. Your new appointment:",
        ChangedByShopNote = "If the new time doesn't suit you, please give us a call.",
        CancelledSubject = (service, date) => $"Booking cancelled: {service}, {date}",
        CancelledTitle = "Your booking has been cancelled",
        CancelledIntroByCustomer = "Your cancellation has been saved. This appointment no longer stands:",
        CancelledIntroByShop = shop => $"We're sorry, {shop} had to cancel this appointment:",
        CancelledByShopNote = "Call us if you'd like to find another time.",
        BookAgain = "Book again",
        ReminderSubject = (service, date, time) => $"Reminder: {service}, {date} at {time}",
        ReminderTitle = "See you soon",
        ReminderIntro = "A quick reminder of your appointment:",
        ResetSubject = shop => $"Your new password for {shop}",
        ResetTitle = "Choose a new password",
        ResetIntro = shop => $"Someone (most likely you) asked for a new password for the {shop} staff dashboard.",
        ResetButton = "Choose a new password",
        ResetExpiry = until => $"The link works until {until} and only once.",
        ResetIgnore = "If this wasn't you, do nothing: your password stays the same.",
        OwnerSubject = (customer, date, time) => $"New online booking: {customer}, {date} at {time}",
        OwnerTitle = "New online booking",
        OwnerIntro = "A booking was just made on the website:",
        OwnerButton = "Open in the calendar",
        OwnerSettingsNote = "You can turn these emails off in Settings → Hours & rules in the staff dashboard.",
        Customer = "Customer",
        EmailLabel = "Email",
        Notes = "Notes",
        TestSubject = shop => $"Test email from {shop}",
        TestIntro = "This is a test email. If you can read it, sending emails works.",
        TestLanguage = "Language",
        TestQueuedAt = "Written at",
        TestSecretLink = "Link with a token (test)"
    };

    public static EmailTexts For(SiteLanguage language) => language == SiteLanguage.English ? English : Albanian;
}
