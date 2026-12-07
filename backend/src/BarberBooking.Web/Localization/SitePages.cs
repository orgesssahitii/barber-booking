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
