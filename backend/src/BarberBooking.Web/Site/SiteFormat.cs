using System.Globalization;
using BarberBooking.Web.Localization;
using Microsoft.Extensions.Localization;

namespace BarberBooking.Web.Site;

/// <summary>Display formats for the public website, per language.</summary>
public static class SiteFormat
{
    /// <summary>Monday first, as calendars in Kosovo and the UK are read.</summary>
    public static readonly IReadOnlyList<DayOfWeek> Week =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    ];

    /// <summary>EUR prices: "8 €" / "8,50 €" in Albanian, "€8" / "€8.50" in English. Whole prices without decimals.</summary>
    public static string Price(decimal amount) => Price(amount, SiteLanguage.Current);

    /// <summary>Same, in a given language (emails are written outside the request's language).</summary>
    public static string Price(decimal amount, SiteLanguage language)
    {
        var number = amount.ToString(amount == decimal.Truncate(amount) ? "N0" : "N2", language.Culture);
        return language == SiteLanguage.English ? $"€{number}" : $"{number} €";
    }

    /// <summary>"30 min", "1 orë 30 min" / "1 h 30 min".</summary>
    public static string Duration(this IStringLocalizer localizer, int minutes) => (minutes / 60, minutes % 60) switch
    {
        (0, var m) => localizer["Duration.Minutes", m],
        (var h, 0) => localizer["Duration.Hours", h],
        (var h, var m) => localizer["Duration.HoursMinutes", h, m]
    };

    /// <summary>Day name in the current language with a capital first letter ("E hënë", "Monday").</summary>
    public static string DayName(DayOfWeek day)
    {
        var name = SiteLanguage.Current.Culture.DateTimeFormat.GetDayName(day);
        return string.IsNullOrEmpty(name) ? name : char.ToUpper(name[0], SiteLanguage.Current.Culture) + name[1..];
    }

    public static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Coordinate(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
