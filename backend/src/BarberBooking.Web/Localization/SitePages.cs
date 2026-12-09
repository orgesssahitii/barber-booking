namespace BarberBooking.Web.Localization;

public enum SitePage
{
    Home,
    Services,
    Gallery,
    Contact,
    Booking
}

/// <summary>
/// The one place that knows every public page's URL in both languages. Controllers route with these
/// constants; the navigation, language switcher, hreflang links and sitemap read them from here.
/// </summary>
public static class SitePages
{
    public const string HomeSq = "/sq";
    public const string HomeEn = "/en";
    public const string ServicesSq = "/sq/sherbimet";
    public const string ServicesEn = "/en/services";
    public const string GallerySq = "/sq/galeria";
    public const string GalleryEn = "/en/gallery";
    public const string ContactSq = "/sq/kontakti";
    public const string ContactEn = "/en/contact";
    public const string BookingSq = "/sq/rezervo";
    public const string BookingEn = "/en/book";

    private static readonly Dictionary<SitePage, (string Sq, string En)> Paths = new()
    {
        [SitePage.Home] = (HomeSq, HomeEn),
        [SitePage.Services] = (ServicesSq, ServicesEn),
        [SitePage.Gallery] = (GallerySq, GalleryEn),
        [SitePage.Contact] = (ContactSq, ContactEn),
        [SitePage.Booking] = (BookingSq, BookingEn)
    };

    /// <summary>
    /// The customer's manage-booking page (link in the confirmation). Not a SitePage: personal, so not in
    /// the navigation or the sitemap. "{token}" is the appointment's ManageToken.
    /// </summary>
    public const string ManageBookingSq = "/sq/rezervimi/{token}";
    public const string ManageBookingEn = "/en/booking/{token}";

    public static string ManageBookingTemplate(SiteLanguage language) =>
        language == SiteLanguage.English ? ManageBookingEn : ManageBookingSq;

    /// <summary>
    /// Staff login and logout. Not SitePages either: no navigation link, not in the sitemap, noindex.
    /// </summary>
    public const string LoginSq = "/sq/hyrje";
    public const string LoginEn = "/en/login";
    public const string LogoutSq = "/sq/dalje";
    public const string LogoutEn = "/en/logout";

    public static string Login(SiteLanguage language) => language == SiteLanguage.English ? LoginEn : LoginSq;

    public static string Logout(SiteLanguage language) => language == SiteLanguage.English ? LogoutEn : LogoutSq;

    /// <summary>Set-password page of a staff invitation; the secret travels as ?token= (query strings are not in the request log).</summary>
    public const string InvitationSq = "/sq/ftesa";
    public const string InvitationEn = "/en/invite";

    public static string Invitation(SiteLanguage language) => language == SiteLanguage.English ? InvitationEn : InvitationSq;

    /// <summary>"Forgot password?": the form that emails a reset link.</summary>
    public const string ForgotPasswordSq = "/sq/harrova-fjalekalimin";
    public const string ForgotPasswordEn = "/en/forgot-password";

    public static string ForgotPassword(SiteLanguage language) => language == SiteLanguage.English ? ForgotPasswordEn : ForgotPasswordSq;

    /// <summary>Where a reset email's link leads: the invitation's set-password page under its own name (?token=).</summary>
    public const string ResetPasswordSq = "/sq/fjalekalim-i-ri";
    public const string ResetPasswordEn = "/en/new-password";

    public static string ResetPassword(SiteLanguage language) => language == SiteLanguage.English ? ResetPasswordEn : ResetPasswordSq;

    /// <summary>The staff dashboard (React app from Part 4; a placeholder page until then).</summary>
    public const string Dashboard = "/admin";

    public static IEnumerable<SitePage> AllPages => Paths.Keys;

    public static string Path(SitePage page, SiteLanguage language) =>
        language == SiteLanguage.English ? Paths[page].En : Paths[page].Sq;

    public static string Path(SitePage page) => Path(page, SiteLanguage.Current);

    /// <summary>Which page (and language) a request path belongs to, or null for anything else.</summary>
    public static (SitePage Page, SiteLanguage Language)? Match(PathString path)
    {
        var value = path.Value?.TrimEnd('/') ?? "";
        foreach (var (page, (sq, en)) in Paths)
        {
            if (string.Equals(value, sq, StringComparison.OrdinalIgnoreCase)) return (page, SiteLanguage.Albanian);
            if (string.Equals(value, en, StringComparison.OrdinalIgnoreCase)) return (page, SiteLanguage.English);
        }
        return null;
    }

    /// <summary>Old Albanian addresses without the /sq prefix (as listed in the original plan) -> new path.</summary>
    public static readonly IReadOnlyDictionary<string, string> LegacyRedirects = new Dictionary<string, string>
    {
        ["/sherbimet"] = ServicesSq,
        ["/galeria"] = GallerySq,
        ["/kontakti"] = ContactSq,
        ["/rezervo"] = BookingSq
    };
}
