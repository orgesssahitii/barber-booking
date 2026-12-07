namespace BarberBooking.Application.Booking.GetAvailableSlots;

public sealed record GetAvailableSlotsResult(
    string ShopSlug,
    int ServiceId,
    DateOnly LocalDate,
    string TimeZone,
    IReadOnlyList<StaffAvailability> Staff,
    IReadOnlyList<MergedSlot> Slots);

/// <summary>The free start times of one staff member.</summary>
public sealed record StaffAvailability(int StaffId, string DisplayName, string Color, IReadOnlyList<SlotTime> Slots);

public sealed record SlotTime(DateTime StartUtc, DateTimeOffset StartLocal);

/// <summary>A start time with every staff member who is free then (for "anyone available").</summary>
public sealed record MergedSlot(DateTime StartUtc, DateTimeOffset StartLocal, IReadOnlyList<int> StaffIds);
