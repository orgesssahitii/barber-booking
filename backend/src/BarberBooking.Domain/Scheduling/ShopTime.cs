namespace BarberBooking.Domain.Scheduling;

/// <summary>Conversions between a shop's local wall-clock time and UTC, with explicit DST rules.</summary>
public static class ShopTime
{
    /// <summary>
    /// Converts a local wall-clock time to UTC. Times that do not exist (spring-forward gap) move forward
    /// to the first real instant; times that occur twice (fall-back overlap) use the first occurrence.
    /// </summary>
    public static DateTime ToUtc(DateTime localWallClock, TimeZoneInfo timeZone)
    {
        var local = DateTime.SpecifyKind(localWallClock, DateTimeKind.Unspecified);

        if (timeZone.IsInvalidTime(local))
        {
            // Use the offset in force just before the gap, which lands on the equivalent instant after it.
            var offsetBefore = timeZone.GetUtcOffset(local.AddHours(-12));
            return DateTime.SpecifyKind(local - offsetBefore, DateTimeKind.Utc);
        }

        if (timeZone.IsAmbiguousTime(local))
        {
            // The first occurrence has the larger offset (summer time).
            var firstOffset = timeZone.GetAmbiguousTimeOffsets(local).Max();
            return DateTime.SpecifyKind(local - firstOffset, DateTimeKind.Utc);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }

    public static DateTime ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo timeZone) =>
        ToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), timeZone);

    /// <summary>A UTC instant as local time with the shop's offset at that instant, e.g. 09:00+02:00.</summary>
    public static DateTimeOffset ToLocal(DateTime utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);

    /// <summary>The shop's calendar date at a UTC instant.</summary>
    public static DateOnly LocalDate(DateTime utc, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(ToLocal(utc, timeZone).DateTime);

    /// <summary>The local day [00:00, next 00:00) as a UTC range (23 or 25 hours long on DST switch days).</summary>
    public static UtcRange DayInUtc(DateOnly date, TimeZoneInfo timeZone) =>
        new(ToUtc(date, TimeOnly.MinValue, timeZone), ToUtc(date.AddDays(1), TimeOnly.MinValue, timeZone));
}
