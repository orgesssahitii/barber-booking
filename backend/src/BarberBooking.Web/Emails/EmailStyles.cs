namespace BarberBooking.Web.Emails;

/// <summary>
/// The site's look for email clients: tables and inline styles only (Gmail, Outlook and phone apps drop
/// most stylesheets and ignore web fonts), the site's colours on a light background (readable in every
/// client, also when printed), Georgia standing in for Playfair Display.
/// </summary>
public static class EmailStyles
{
    public const string Sans = "'Segoe UI',Helvetica,Arial,sans-serif";
    public const string Serif = "Georgia,'Times New Roman',serif";

    public const string Page = "#f3eee6";      // site --cream
    public const string Card = "#ffffff";
    public const string Header = "#17171a";    // site --charcoal
    public const string Accent = "#c9a46a";    // site --accent (button)
    public const string AccentText = "#dcb97e"; // shop name on the dark header
    public const string AccentInk = "#1b1509"; // text on the button
    public const string Link = "#8a6a35";      // darker brass: readable on white
    public const string Ink = "#1f1f23";
    public const string Muted = "#6b6457";
    public const string Line = "#eee6d8";
    public const string FooterBackground = "#faf7f2";
}
