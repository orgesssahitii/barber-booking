using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Booking.GetAvailableSlots;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Calendar.Common;

/// <summary>Why a start time is not one of the normal free slots.</summary>
public static class PlacementCodes
{
    // Conflicts: never allowed, not even with confirmation (that would be a double booking).
    public const string OverlapsAppointment = "overlaps_appointment";
    public const string TimeOff = "time_off";

    // Warnings: staff may book anyway after confirming.
    public const string LeadTime = "lead_time";           // less than 60 min from now (or already started today)
    public const string OutsideHours = "outside_hours";   // outside the staff member's shift or the shop's opening hours
    public const string Buffer = "buffer";                // only the clean-up buffer touches another appointment
    public const string NotOffered = "not_offered";       // fits, but not a time on the booking grid
}

/// <summary>Empty lists = a normal free slot.</summary>
public sealed record Placement(IReadOnlyList<string> Conflicts, IReadOnlyList<string> Warnings)
{
    public bool IsNormalSlot => Conflicts.Count == 0 && Warnings.Count == 0;
}

/// <summary>
/// Booking rules for staff (quick add, move). The same SlotCalculator as online booking decides what is a
/// normal slot. Staff know things the rules don't (a walk-in sitting in the chair, a barber staying late), so
/// a start that breaks only "soft" rules can be booked after an explicit confirmation; overlapping another
/// appointment or time off can never be.
/// </summary>
public sealed class StaffBookingRules(IApplicationDbContext db, BookingSchedule schedule)
{
    /// <summary>Staff can book further ahead than customers (e.g. the next wedding season).</summary>
    public const int MaxDaysAhead = 365;

    /// <summary>The start must exist in the shop's zone, be today or later (a walk-in may have started already) and within a year.</summary>
    public static Error? CheckStartTime(DateTime startLocal, ShopInfo shop, DateTime nowUtc, string field, out DateTime startUtc)
    {
        startUtc = ShopTime.ToUtc(startLocal, shop.TimeZone);
        if (ShopTime.ToLocal(startUtc, shop.TimeZone).DateTime != startLocal)
            return Invalid("booking.start_does_not_exist", "This time does not exist in the shop's time zone (clock change).");

        var date = DateOnly.FromDateTime(startLocal);
        var today = shop.Today(nowUtc);
        if (date < today)
            return Invalid("booking.start_in_past", "Appointments can be added from today on.");
        if (date > today.AddDays(MaxDaysAhead))
            return Invalid("booking.start_too_far", $"Appointments can be added at most {MaxDaysAhead} days ahead.");
        return null;

        Error Invalid(string code, string message) =>
            Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });
    }

    /// <summary>
    /// Is this a normal slot, and if not, why not? Call inside the staff-day lock, so the answer stays true until commit.
    /// Also returns the day's schedule (the free slots for a 409 answer).
    /// </summary>
    public async Task<(Placement Placement, Dictionary<int, StaffDaySchedule> Schedules)> CheckAsync(
        ShopInfo shop, ServiceInfo service, int staffId, DateTime startLocal, DateTime startUtc, DateTime nowUtc,
        int? ignoreAppointmentId, CancellationToken cancellationToken)
    {
        var localDate = DateOnly.FromDateTime(startLocal);
        var schedules = await schedule.ComputeAsync(shop, service, [staffId], localDate, nowUtc, ignoreAppointmentId, cancellationToken);
        if (schedules[staffId].Slots.Any(s => s.StartUtc == startUtc))
            return (new Placement([], []), schedules);

        var endUtc = startUtc.AddMinutes(service.DurationMinutes);
        var endWithBufferUtc = endUtc.AddMinutes(service.BufferAfterMinutes);

        // Hard conflicts: the appointment itself (not the buffers) overlaps someone else's, or time off.
        var searchFromUtc = startUtc.AddDays(-1);
        var nearby = await db.Appointments.AsNoTracking()
            .Where(a => a.StaffId == staffId && a.Status != AppointmentStatus.Cancelled && a.Id != ignoreAppointmentId
                        && a.StartUtc >= searchFromUtc && a.StartUtc < endWithBufferUtc)
            .Select(a => new { a.StartUtc, a.EndUtc, a.Service.BufferAfterMinutes })
            .ToListAsync(cancellationToken);
        var onTimeOff = await db.TimeOffs.AsNoTracking()
            .AnyAsync(t => t.StaffId == staffId && t.StartUtc < endUtc && t.EndUtc > startUtc, cancellationToken);

        var conflicts = new List<string>();
        if (nearby.Any(a => a.StartUtc < endUtc && a.EndUtc > startUtc))
            conflicts.Add(PlacementCodes.OverlapsAppointment);
        if (onTimeOff)
            conflicts.Add(PlacementCodes.TimeOff);
        if (conflicts.Count > 0)
            return (new Placement(conflicts, []), schedules);

        // Soft rules.
        var warnings = new List<string>();
        if (startUtc < nowUtc.AddMinutes(BookingSchedule.MinimumLeadMinutes))
            warnings.Add(PlacementCodes.LeadTime);
        if (!await FitsWorkingHoursAsync(shop, staffId, startLocal, endUtc, cancellationToken))
            warnings.Add(PlacementCodes.OutsideHours);
        if (nearby.Any(a => a.StartUtc < endWithBufferUtc && a.EndUtc.AddMinutes(a.BufferAfterMinutes) > startUtc))
            warnings.Add(PlacementCodes.Buffer);
        if (warnings.Count == 0)
            warnings.Add(PlacementCodes.NotOffered);

        return (new Placement([], warnings), schedules);
    }

    /// <summary>Inside one window where the shop is open AND the staff member works (wall-clock times of that day).</summary>
    private async Task<bool> FitsWorkingHoursAsync(
        ShopInfo shop, int staffId, DateTime startLocal, DateTime endUtc, CancellationToken cancellationToken)
    {
        var endLocal = ShopTime.ToLocal(endUtc, shop.TimeZone).DateTime;
        if (endLocal.Date != startLocal.Date)
            return false;

        var day = startLocal.DayOfWeek;
        var opening = await db.OpeningHours.AsNoTracking()
            .Where(o => o.ShopId == shop.Id && o.DayOfWeek == day)
            .Select(o => new { o.OpenTime, o.CloseTime })
            .ToListAsync(cancellationToken);
        var shifts = await db.WorkingHours.AsNoTracking()
            .Where(w => w.StaffId == staffId && w.DayOfWeek == day)
            .Select(w => new { w.StartTime, w.EndTime })
            .ToListAsync(cancellationToken);

        var start = TimeOnly.FromDateTime(startLocal);
        var end = TimeOnly.FromDateTime(endLocal);
        return opening.Any(o => shifts.Any(w =>
            Later(o.OpenTime, w.StartTime) <= start && end <= Earlier(o.CloseTime, w.EndTime)));

        static TimeOnly Later(TimeOnly a, TimeOnly b) => a > b ? a : b;
        static TimeOnly Earlier(TimeOnly a, TimeOnly b) => a < b ? a : b;
    }

    /// <summary>409 for a hard conflict: the reasons and that staff member's free slots that day.</summary>
    public static Error SlotTaken(Placement placement, ShopInfo shop, ServiceInfo service, StaffInfo staff,
        DateOnly localDate, IReadOnlyDictionary<int, StaffDaySchedule> schedules) =>
        Error.Conflict("booking.slot_taken", "This time is not free for this staff member.",
            new Dictionary<string, object?>
            {
                ["conflicts"] = placement.Conflicts,
                ["availableSlots"] = GetAvailableSlotsHandler.BuildResult(shop, service, localDate, [staff], schedules)
            });

    /// <summary>409 asking for confirmation: send the same request again with overrideWarnings = true to book anyway.</summary>
    public static Error NeedsConfirmation(Placement placement) =>
        Error.Conflict("booking.needs_confirmation",
            "This time is outside the normal booking rules. Confirm to book it anyway.",
            new Dictionary<string, object?> { ["warnings"] = placement.Warnings });

    /// <summary>Service details for staff: also inactive services (an old booking can still be moved).</summary>
    public Task<ServiceInfo?> FindServiceAsync(int serviceId, CancellationToken cancellationToken) =>
        db.Services.AsNoTracking()
            .Where(s => s.Id == serviceId)
            .Select(s => new ServiceInfo(s.Id, s.Name, s.NameEn, s.DurationMinutes, s.BufferAfterMinutes, s.Price))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>An active staff member of the current shop who offers the service.</summary>
    public Task<StaffInfo?> FindStaffForServiceAsync(int staffId, int serviceId, CancellationToken cancellationToken) =>
        db.Staff.AsNoTracking()
            .Where(s => s.Id == staffId && s.IsActive && s.Services.Any(sv => sv.Id == serviceId))
            .Select(s => new StaffInfo(s.Id, s.DisplayName, s.Color))
            .SingleOrDefaultAsync(cancellationToken);
}
