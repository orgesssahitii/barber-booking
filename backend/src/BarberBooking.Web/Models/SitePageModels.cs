using BarberBooking.Application.Gallery.GetPublishedGallery;
using BarberBooking.Application.Shops.GetPublicShop;
using BarberBooking.Domain.Customers;
using BarberBooking.Web.Site;

namespace BarberBooking.Web.Models;

/// <summary>What every public page (and the layout) gets: the shop from the database and the shop's "today".</summary>
public record SitePageModel(PublicShopDto Shop, DateOnly Today)
{
    /// <summary>tel: link in international format, or null when the shop has no (valid) phone.</summary>
    public string? PhoneHref => PhoneNumbers.TryNormalize(Shop.Phone, out var e164) ? $"tel:{e164}" : null;

    /// <summary>Logo in the header and footer (default brand files until the owner uploads one).</summary>
    public BrandImage Logo => BrandAssets.LogoFor(BrandAssets.FromUpload(Shop.Logo));

    public bool HasLocation => Shop.Latitude is not null && Shop.Longitude is not null;

    private string LatLng => $"{SiteFormat.Coordinate(Shop.Latitude ?? 0)},{SiteFormat.Coordinate(Shop.Longitude ?? 0)}";

    /// <summary>Google Maps embed without an API key.</summary>
    public string MapEmbedUrl => $"https://maps.google.com/maps?q={LatLng}&z=16&output=embed";

    /// <summary>
    /// Route planner to the shop: to the map pin, else to the address (the owner may have removed the pin), else null.
    /// </summary>
    public string? DirectionsUrl => HasLocation
        ? $"https://www.google.com/maps/dir/?api=1&destination={LatLng}"
        : Shop.Address is { } address
            ? "https://www.google.com/maps/dir/?api=1&destination=" + Uri.EscapeDataString($"{Shop.Name}, {address}")
            : null;

    /// <summary>The shop's social pages that are set, in a fixed order (footer, contact page, schema.org sameAs).</summary>
    public IReadOnlyList<SocialLink> SocialLinks =>
        new[] { new SocialLink("Instagram", Shop.InstagramUrl), new SocialLink("Facebook", Shop.FacebookUrl), new SocialLink("TikTok", Shop.TikTokUrl) }
            .Where(l => l.Url is not null)
            .ToList();

    /// <summary>Opening hours of a weekday, e.g. "09:00 – 20:00"; null when closed. Several rows = split day.</summary>
    public string? HoursFor(DayOfWeek day)
    {
        var ranges = Shop.OpeningHours.Where(o => o.DayOfWeek == day).OrderBy(o => o.OpenTime).ToList();
        return ranges.Count == 0
            ? null
            : string.Join(", ", ranges.Select(o => $"{SiteFormat.Time(o.OpenTime)} – {SiteFormat.Time(o.CloseTime)}"));
    }
}

/// <summary>A social media page; Url was checked when saved (https, a host of that network).</summary>
public sealed record SocialLink(string Network, string? Url);

public sealed record HomePageModel(PublicShopDto Shop, DateOnly Today, IReadOnlyList<GalleryImageDto> Gallery)
    : SitePageModel(Shop, Today);

/// <summary>The customer's manage-booking page: the React widget loads the booking for this token.</summary>
public sealed record ManageBookingPageModel(PublicShopDto Shop, DateOnly Today, string Token)
    : SitePageModel(Shop, Today);

/// <summary>
/// The gallery page. Filters = departments that have published photos (only shown when there are two or more);
/// SelectedDepartmentId = the ?department= filter in use (null = all).
/// </summary>
public sealed record GalleryPageModel(
    PublicShopDto Shop,
    DateOnly Today,
    IReadOnlyList<GalleryImageDto> Gallery,
    IReadOnlyList<PublicDepartmentDto> Filters,
    int? SelectedDepartmentId)
    : SitePageModel(Shop, Today);

/// <summary>The photo grid + lightbox (_GalleryGrid); ShopName feeds the alt text of photos without a caption.</summary>
public sealed record GalleryGridModel(IReadOnlyList<GalleryImageDto> Images, string ShopName);
