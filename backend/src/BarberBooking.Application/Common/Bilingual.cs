using System.Diagnostics.CodeAnalysis;

namespace BarberBooking.Application.Common;

/// <summary>
/// Rule for content stored in two languages (Name / NameEn, Description / DescriptionEn, ...):
/// Albanian is the default and always present; English is shown when the visitor reads English and an
/// English value exists, otherwise the Albanian value is used.
/// </summary>
public static class Bilingual
{
    public const string Albanian = "sq";
    public const string English = "en";

    [return: NotNullIfNotNull(nameof(albanian))]
    public static string? Pick(string? albanian, string? english, string language) =>
        language == English && !string.IsNullOrWhiteSpace(english) ? english : albanian;
}
