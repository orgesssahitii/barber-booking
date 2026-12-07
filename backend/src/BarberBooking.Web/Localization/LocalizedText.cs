using System.Diagnostics.CodeAnalysis;
using BarberBooking.Application.Common;

namespace BarberBooking.Web.Localization;

/// <summary>Views use this for bilingual database fields: <c>@LocalizedText.Pick(service.Name, service.NameEn)</c>.</summary>
public static class LocalizedText
{
    [return: NotNullIfNotNull(nameof(albanian))]
    public static string? Pick(string? albanian, string? english) =>
        Bilingual.Pick(albanian, english, SiteLanguage.Current.Code);
}
