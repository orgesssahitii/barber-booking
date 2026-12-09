using BarberBooking.Domain.Enums;

namespace BarberBooking.Application.Common;

/// <summary>
/// Something in a shop's calendar changed. Deliberately small (no names, no phone numbers): open dashboards
/// only learn "these columns on these days changed" and reload them through the API, which checks access.
/// </summary>
public sealed record CalendarChange(
    int ShopId,
    string Kind,
    IReadOnlyList<int> StaffIds,
    IReadOnlyList<DateOnly> Dates,
    int? AppointmentId = null,
    BookingSource? Source = null);

public static class CalendarChangeKinds
{
    public const string AppointmentCreated = "appointment.created";
    public const string AppointmentUpdated = "appointment.updated";
    public const string TimeOffChanged = "timeoff.changed";

    /// <summary>Services, staff, shifts or opening hours changed: dashboards reload their calendar setup.</summary>
    public const string SetupChanged = "setup.changed";
}

/// <summary>Tells open calendars about a change (SignalR in Web). Called after the change is committed; never throws.</summary>
public interface ICalendarNotifier
{
    Task NotifyAsync(CalendarChange change, CancellationToken cancellationToken = default);
}
