using System.Globalization;
using BarberBooking.Application.Common;

namespace BarberBooking.Web.Localization;

/// <summary>
/// The two site languages. Code is what appears in URLs and hreflang ("sq", "en"); Culture drives
/// formatting (sq-XK = Albanian as used in Kosovo: day names, decimal comma) and resource lookup.
/// </summary>
public sealed record SiteLanguage(string Code, string CultureName, string NativeName)
{
    public static readonly SiteLanguage Albanian = new(Bilingual.Albanian, "sq-XK", "Shqip");
    public static readonly SiteLanguage English = new(Bilingual.English, "en-GB", "English");

    public static readonly SiteLanguage Default = Albanian;
    public static readonly IReadOnlyList<SiteLanguage> All = [Albanian, English];

    public CultureInfo Culture => CultureInfo.GetCultureInfo(CultureName);

    public SiteLanguage Other => this == Albanian ? English : Albanian;

    public static SiteLanguage? FromCode(string? code) =>
        All.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The language of the current request (set by <see cref="PathCultureProvider"/>).</summary>
    public static SiteLanguage Current =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == English.Code ? English : Albanian;
}
