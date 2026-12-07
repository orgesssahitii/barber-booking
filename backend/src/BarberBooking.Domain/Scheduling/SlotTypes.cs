namespace BarberBooking.Domain.Scheduling;

/// <summary>A wall-clock range in the shop's local time on one day, e.g. 09:00–17:00. End must be after Start.</summary>
public readonly record struct LocalTimeRange(TimeOnly Start, TimeOnly End);

/// <summary>A range of instants in UTC, end exclusive.</summary>
public readonly record struct UtcRange(DateTime StartUtc, DateTime EndUtc);

/// <summary>An existing appointment that blocks the staff member, plus the cleanup buffer of its service.</summary>
public readonly record struct BookedAppointment(DateTime StartUtc, DateTime EndUtc, int BufferAfterMinutes);

/// <summary>A bookable start time. StartLocal carries the shop's UTC offset for that instant (+01:00 or +02:00).</summary>
public readonly record struct AvailableSlot(DateTime StartUtc, DateTimeOffset StartLocal);

/// <summary>Everything the slot calculator needs for one staff member on one local date.</summary>
public sealed record SlotRequest
{
    /// <summary>The day to search, in the shop's local calendar.</summary>
    public required DateOnly LocalDate { get; init; }

    /// <summary>IANA or Windows time zone id of the shop, e.g. "Europe/Belgrade".</summary>
    public required string TimeZoneId { get; init; }

    /// <summary>Shop opening hours for that weekday (empty = closed).</summary>
    public required IReadOnlyList<LocalTimeRange> OpeningHours { get; init; }

    /// <summary>The staff member's working hours for that weekday; several ranges = split shift (empty = not working).</summary>
    public required IReadOnlyList<LocalTimeRange> WorkingHours { get; init; }

    /// <summary>The staff member's time off that may touch this day.</summary>
    public IReadOnlyList<UtcRange> TimeOff { get; init; } = [];

    /// <summary>
    /// The staff member's existing appointments that may touch this day. The caller passes only
    /// appointments that still block time (i.e. not Cancelled).
    /// </summary>
    public IReadOnlyList<BookedAppointment> Appointments { get; init; } = [];

    public required int DurationMinutes { get; init; }
    public int BufferAfterMinutes { get; init; }
    public int SlotIntervalMinutes { get; init; } = 15;

    /// <summary>The current instant (passed in, never read from the clock, so results are testable).</summary>
    public required DateTime NowUtc { get; init; }

    /// <summary>No slot may start earlier than NowUtc + this many minutes.</summary>
    public int MinimumLeadMinutes { get; init; } = 60;
}
