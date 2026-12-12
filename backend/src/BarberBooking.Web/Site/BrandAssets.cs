using BarberBooking.Application.Media;

namespace BarberBooking.Web.Site;

/// <summary>An image with its pixel size (width/height attributes reserve the space: no layout shift).</summary>
public sealed record BrandImage(string Url, int Width, int Height)
{
    /// <summary>Width that keeps the aspect ratio at the given height (emails need both numbers).</summary>
    public int WidthAt(int height) => (int)Math.Round((double)Width * height / Height);
}

/// <summary>
/// The default brand files in wwwroot/images/brand (Olluri Hair's logo). The logo is made for DARK backgrounds
/// only (white letters, face cut out of the gold): never place it on white or light surfaces.
/// A logo uploaded by the owner (Profile page) overrides <see cref="Wordmark"/>: resolve it in
/// <see cref="LogoFor"/> / <see cref="MarkFor"/>, the one place the website (SitePageModel), the emails
/// (ShopEmailInfo) and the staff dashboard (DashboardPageModel) ask.
/// </summary>
public static class BrandAssets
{
    /// <summary>Full logo "OLLURI HAIR – Man &amp; Woman Studio", transparent PNG.</summary>
    public static readonly BrandImage Wordmark = new("/images/brand/logo-wordmark.png", 507, 114);

    /// <summary>The icon alone (gold profile), transparent PNG.</summary>
    public static readonly BrandImage Mark = new("/images/brand/logo-mark.png", 290, 322);

    // Icons generated from logo-mark-square.png (dark square background, so fine anywhere).
    public const string FaviconIco = "/favicon.ico";
    public const string Favicon16 = "/images/brand/favicon-16x16.png";
    public const string Favicon32 = "/images/brand/favicon-32x32.png";
    public const string AppleTouchIcon = "/images/brand/apple-touch-icon.png";
    public const string Icon192 = "/images/brand/icon-192.png"; // PWA manifest (Phase 4)
    public const string Icon512 = "/images/brand/icon-512.png"; // PWA manifest (Phase 4)

    /// <summary>1200×630 share image: the wordmark on the site's charcoal.</summary>
    public const string OgImage = "/images/og-image.png";

    /// <summary>The shop's logo: its own uploaded one when set, else the default wordmark.</summary>
    public static BrandImage LogoFor(BrandImage? uploaded) => uploaded ?? Wordmark;

    /// <summary>
    /// The icon for tight spaces (dashboard top bar on phones): the uploaded square icon, else the default icon
    /// while the default logo is used. An uploaded logo without an icon gives null: callers show the logo smaller.
    /// </summary>
    public static BrandImage? MarkFor(BrandImage? uploadedLogo, BrandImage? uploadedMark = null) =>
        uploadedMark ?? (uploadedLogo is null ? Mark : null);

    /// <summary>
    /// An uploaded logo for the header, footer and dashboard bar: shown 36–44 px high, so ~200 px wide, ~400 px on
    /// sharp screens. The smallest WebP at least 480 px wide is plenty (logos are small files anyway).
    /// </summary>
    public static BrandImage? FromUpload(PublicImageDto? image) =>
        image is null ? null : FromVariants(image.Variants, image.Width, image.Height);

    public static BrandImage? FromUpload(UploadedImageDto? image) =>
        image is null ? null : FromVariants(image.Variants, image.Width, image.Height);

    /// <summary>For emails: the JPEG/PNG fallback (some email programs cannot show WebP).</summary>
    public static BrandImage? ForEmail(UploadedImageDto? image) =>
        image is null ? null : new BrandImage(image.FallbackUrl, image.Width, image.Height);

    private static BrandImage FromVariants(IReadOnlyList<ImageVariantDto> variants, int width, int height)
    {
        var chosen = variants.FirstOrDefault(v => v.Width >= 480) ?? variants[^1];
        return new BrandImage(chosen.Url, width, height);
    }
}
