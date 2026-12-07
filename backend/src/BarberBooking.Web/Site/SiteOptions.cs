namespace BarberBooking.Web.Site;

/// <summary>Settings for the public website ("Site" section in appsettings.json).</summary>
public sealed class SiteOptions
{
    public const string Section = "Site";

    /// <summary>The shop this website shows. One shop per deployment for now; by host name later.</summary>
    public string ShopSlug { get; set; } = "olluri-hair";

    /// <summary>
    /// Public address used in canonical/hreflang/Open Graph links and the sitemap, e.g. "https://ollurihair.com".
    /// Empty = taken from the request (fine locally; set it in production behind a proxy).
    /// </summary>
    public string? BaseUrl { get; set; }

    public string AbsoluteUrl(HttpRequest request, string path)
    {
        var baseUrl = string.IsNullOrWhiteSpace(BaseUrl) ? $"{request.Scheme}://{request.Host}" : BaseUrl.TrimEnd('/');
        return baseUrl + path;
    }
}
