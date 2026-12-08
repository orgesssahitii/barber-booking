using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;

namespace BarberBooking.Application.Calendar.GetCalendar;

/// <summary>Local dates, both inclusive. Department = the service's department.</summary>
public sealed record GetCalendarQuery(DateOnly From, DateOnly To, int? DepartmentId, int? StaffId, bool IncludeCancelled);

/// <summary>Appointments of the current shop for the calendar (day or week view), ordered by start.</summary>
public sealed class GetCalendarHandler(IApplicationDbContext db, StaffAppointments appointments)
{
    /// <summary>A week view needs 7 days; allow up to 6 weeks (a month view later) and no more.</summary>
    public const int MaxDays = 42;

    public async Task<Result<IReadOnlyList<StaffAppointmentDto>>> HandleAsync(GetCalendarQuery query, CancellationToken cancellationToken = default)
    {
        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber >= MaxDays)
        {
            return Error.Validation("calendar.invalid_range", $"'to' must be on or after 'from', at most {MaxDays} days.",
                new Dictionary<string, string[]> { ["to"] = [$"Use a range of 1 to {MaxDays} days."] });
        }

        var timeZone = await appointments.ShopTimeZoneAsync(cancellationToken);
        var fromUtc = ShopTime.DayInUtc(query.From, timeZone).StartUtc;
        var toUtc = ShopTime.DayInUtc(query.To, timeZone).EndUtc;

        var rows = db.Appointments.Where(a => a.StartUtc >= fromUtc && a.StartUtc < toUtc);
        if (!query.IncludeCancelled)
            rows = rows.Where(a => a.Status != AppointmentStatus.Cancelled);
        if (query.DepartmentId is { } departmentId)
            rows = rows.Where(a => a.Service.DepartmentId == departmentId);
        if (query.StaffId is { } staffId)
            rows = rows.Where(a => a.StaffId == staffId);

        return await appointments.LoadAsync(rows.OrderBy(a => a.StartUtc).ThenBy(a => a.StaffId), cancellationToken);
    }
}
