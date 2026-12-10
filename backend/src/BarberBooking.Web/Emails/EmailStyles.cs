namespace BarberBooking.Web.Emails;

/// <summary>
/// The site's look for email clients: tables and inline styles only (Gmail, Outlook and phone apps drop
/// most stylesheets and ignore web fonts), the site's colours on a light background (readable in every
/// client, also when printed), Georgia standing in for Playfair Display. The logo sits only on the dark
/// <see cref="Header"/> band: it is drawn for dark backgrounds.
/// </summary>
public static class EmailStyles
{
    public const string Sans = "'Segoe UI',Helvetica,Arial,sans-serif";
    public const string Serif = "Georgia,'Times New Roman',serif";

    public const string Page = "#f3eee6";      // site --cream
    public const string Card = "#ffffff";
    public const string Header = "#17171a";    // site --charcoal
    public const string Accent = "#d5b36b";    // site --accent = the logo's gold (button)
    public const string AccentText = "#e2c58a"; // site --accent-strong: logo alt text on the dark header
    public const string AccentInk = "#1b1509"; // text on the button
    public const string Link = "#80642c";      // the logo's gold, darkened: readable on white
    public const string Ink = "#1f1f23";
    public const string Muted = "#6b6457";
    public const string Line = "#eee6d8";
    public const string FooterBackground = "#faf7f2";
}
