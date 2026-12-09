using System.Globalization;
using BarberBooking.Web.Localization;

namespace BarberBooking.Web.Emails;

/// <summary>The shop as emails show it (header, footer, map link).</summary>
public sealed record ShopEmailInfo(int Id, string Name, string TimeZone, string? Address, string? Phone, string? Email, string? MapsUrl)
{
    /// <summary>"tel:+38344123456" for the click-to-call link, from the shop's phone as written.</summary>
    public string? PhoneHref => Phone is null ? null : "tel:" + new string(Phone.Where(c => char.IsDigit(c) || c == '+').ToArray());

    /// <summary>Google Maps link: exact coordinates when known, else a search for the name and address.</summary>
    public static string? MapsLink(string name, string? address, double? latitude, double? longitude)
    {
        const string search = "https://www.google.com/maps/search/?api=1&query=";
        if (latitude is { } lat && longitude is { } lng)
            return search + lat.ToString("0.######", CultureInfo.InvariantCulture) + "," + lng.ToString("0.######", CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(address) ? null : search + Uri.EscapeDataString($"{name}, {address}");
    }
}

/// <summary>Everything a template needs besides its own model: shop, language, texts, links.</summary>
public sealed record EmailContext(ShopEmailInfo Shop, SiteLanguage Language, EmailTexts Texts, EmailLinks Links)
{
    public string HomeUrl => Links.Absolute(SitePages.Path(SitePage.Home, Language));
}
