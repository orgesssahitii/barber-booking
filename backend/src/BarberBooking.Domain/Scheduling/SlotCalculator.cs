namespace BarberBooking.Domain.Scheduling;

/// <summary>
/// Finds the free start times for one staff member and one service on one local date.
/// Pure: no database, no clock; everything comes in through <see cref="SlotRequest"/>.
///
/// Algorithm:
/// 1. Open windows (local wall-clock): intersect the shop's opening hours with the staff member's
///    working hours, then merge overlaps. Working hours wider than opening hours get clipped here.
/// 2. Convert each window's start and end to UTC with the shop's time zone, using the local date.
///    This is where DST is handled: 09:00 on a summer day is 07:00Z, on a winter day 08:00Z.
///    Wall-clock times that do not exist (spring-forward gap) move forward to the first real
///    instant; times that occur twice (fall-back overlap) use the first occurrence.
/// 3. Busy intervals (UTC): every time off, and every existing appointment extended by its own
///    BufferAfterMinutes. Sort and merge them.
/// 4. Free windows = open windows minus busy intervals.
/// 5. Walk each free window from its start in SlotIntervalMinutes steps. A start is valid when
///    [start, start + duration + buffer) ends inside the free window. Because walking starts at
///    each free window's own start, the day stays tightly packed (after an appointment ending at
///    10:20 the next slot is 10:20, not 10:30).
/// 6. Drop starts before NowUtc + MinimumLeadMinutes (this also empties past dates).
/// The walk happens in UTC, so a window crossing a DST switch still yields real, evenly spaced instants.
/// </summary>
public static class SlotCalculator
{
    public static IReadOnlyList<AvailableSlot> FindSlots(SlotRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.DurationMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(request), "DurationMinutes must be positive.");
        if (request.BufferAfterMinutes < 0)
            throw new ArgumentOutOfRangeException(nameof(request), "BufferAfterMinutes cannot be negative.");
        if (request.SlotIntervalMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(request), "SlotIntervalMinutes must be positive.");
        if (request.MinimumLeadMinutes < 0)
            throw new ArgumentOutOfRangeException(nameof(request), "MinimumLeadMinutes cannot be negative.");

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(request.TimeZoneId);

        // 1 + 2: open windows in UTC
        var openWindows = Merge(
            Intersect(request.OpeningHours, request.WorkingHours)
                .Select(w => new UtcRange(
                    LocalToUtc(request.LocalDate, w.Start, timeZone),
                    LocalToUtc(request.LocalDate, w.End, timeZone))));
        if (openWindows.Count == 0) return [];

        // 3: busy intervals in UTC
        var busy = Merge(
            request.TimeOff.Select(t => new UtcRange(AsUtc(t.StartUtc), AsUtc(t.EndUtc)))
                .Concat(request.Appointments.Select(a => new UtcRange(
                    AsUtc(a.StartUtc),
                    AsUtc(a.EndUtc).AddMinutes(a.BufferAfterMinutes)))));

        // 4–6
        var needed = TimeSpan.FromMinutes(request.DurationMinutes + request.BufferAfterMinutes);
        var step = TimeSpan.FromMinutes(request.SlotIntervalMinutes);
        var earliestStart = AsUtc(request.NowUtc).AddMinutes(request.MinimumLeadMinutes);

        var slots = new List<AvailableSlot>();
        foreach (var free in Subtract(openWindows, busy))
        {
            for (var start = free.StartUtc; start + needed <= free.EndUtc; start += step)
            {
                if (start < earliestStart) continue;
                slots.Add(new AvailableSlot(start, TimeZoneInfo.ConvertTime(new DateTimeOffset(start), timeZone)));
            }
        }

        return slots;   // already ordered: free windows are sorted and do not overlap
    }

    /// <summary>All pairwise intersections of two sets of local ranges (empty or reversed ranges are ignored).</summary>
    private static IEnumerable<LocalTimeRange> Intersect(
        IReadOnlyList<LocalTimeRange> first, IReadOnlyList<LocalTimeRange> second)
    {
        foreach (var a in first)
        foreach (var b in second)
        {
            var start = a.Start > b.Start ? a.Start : b.Start;
            var end = a.End < b.End ? a.End : b.End;
            if (start < end) yield return new LocalTimeRange(start, end);
        }
    }

    /// <summary>Sorts ranges and merges overlapping or touching ones; drops empty ranges.</summary>
    private static List<UtcRange> Merge(IEnumerable<UtcRange> ranges)
    {
        var merged = new List<UtcRange>();
        foreach (var range in ranges.Where(r => r.StartUtc < r.EndUtc).OrderBy(r => r.StartUtc))
        {
            if (merged.Count > 0 && range.StartUtc <= merged[^1].EndUtc)
            {
                var last = merged[^1];
                merged[^1] = last with { EndUtc = range.EndUtc > last.EndUtc ? range.EndUtc : last.EndUtc };
            }
            else
            {
                merged.Add(range);
            }
        }
        return merged;
    }

    /// <summary>Removes the busy ranges from the windows. Both inputs are sorted and merged.</summary>
    private static List<UtcRange> Subtract(List<UtcRange> windows, List<UtcRange> busy)
    {
        var free = new List<UtcRange>();
        foreach (var window in windows)
        {
            var cursor = window.StartUtc;
            foreach (var b in busy)
            {
                if (b.EndUtc <= cursor) continue;           // entirely before what is left
                if (b.StartUtc >= window.EndUtc) break;     // entirely after the window
                if (b.StartUtc > cursor) free.Add(new UtcRange(cursor, b.StartUtc));
                cursor = b.EndUtc;
                if (cursor >= window.EndUtc) break;
            }
            if (cursor < window.EndUtc) free.Add(new UtcRange(cursor, window.EndUtc));
        }
        return free;
    }

    /// <summary>Converts a wall-clock time on a local date to UTC, handling DST gaps and overlaps.</summary>
    private static DateTime LocalToUtc(DateOnly date, TimeOnly time, TimeZoneInfo timeZone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);

        if (timeZone.IsInvalidTime(local))
        {
            // Spring-forward gap (e.g. 02:30 on the last Sunday of March does not exist).
            // Use the offset in force just before the gap, which lands on the equivalent instant after it.
            var offsetBefore = timeZone.GetUtcOffset(local.AddHours(-12));
            return DateTime.SpecifyKind(local - offsetBefore, DateTimeKind.Utc);
        }

        if (timeZone.IsAmbiguousTime(local))
        {
            // Fall-back overlap (e.g. 02:30 on the last Sunday of October happens twice): take the first one,
            // which is the one with the larger offset (summer time).
            var firstOffset = timeZone.GetAmbiguousTimeOffsets(local).Max();
            return DateTime.SpecifyKind(local - firstOffset, DateTimeKind.Utc);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }

    /// <summary>EF Core returns DateTime with Kind=Unspecified; values in this system are always UTC.</summary>
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
