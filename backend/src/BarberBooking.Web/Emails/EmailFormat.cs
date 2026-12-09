using System.Globalization;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Site;

namespace BarberBooking.Web.Emails;

/// <summary>Dates, times and prices in an email's language. Times are the shop's wall clock, never converted.</summary>
public static class EmailFormat
{
    /// <summary>"E martë, 8 qershor 2027" / "Tuesday 8 June 2027".</summary>
    public static string Date(DateTimeOffset local, SiteLanguage language)
    {
        var text = local.ToString(language == SiteLanguage.English ? "dddd d MMMM yyyy" : "dddd, d MMMM yyyy", language.Culture);
        return char.ToUpper(text[0], language.Culture) + text[1..];
    }

    /// <summary>"8 qershor" / "8 June", for subjects.</summary>
    public static string ShortDate(DateTimeOffset local, SiteLanguage language) =>
        local.ToString("d MMMM", language.Culture);

    public static string Time(DateTimeOffset local) => local.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"8 qershor, ora 18:00" / "8 June at 18:00", inside a sentence.</summary>
    public static string ShortDateTime(DateTimeOffset local, SiteLanguage language) =>
        language == SiteLanguage.English
            ? $"{ShortDate(local, language)} at {Time(local)}"
            : $"më {ShortDate(local, language)}, ora {Time(local)}";

    public static string Price(decimal amount, SiteLanguage language) => SiteFormat.Price(amount, language);
}
