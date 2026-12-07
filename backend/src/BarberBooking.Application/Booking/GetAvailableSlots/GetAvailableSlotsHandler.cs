using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Booking.GetAvailableSlots;

/// <summary>
/// Loads exactly what the SlotCalculator needs for one day (small projections, no tracking),
/// runs it once per candidate staff member and merges the results.
/// </summary>
public sealed class GetAvailableSlotsHandler(
    IApplicationDbContext db,
    IValidator<GetAvailableSlotsQuery> validator,
    TimeProvider clock)
{
    public const int MaxDaysAhead = 28;
    public const int MinimumLeadMinutes = 60;

    public async Task<Result<GetAvailableSlotsResult>> HandleAsync(
        GetAvailableSlotsQuery query, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            return Error.Validation("slots.invalid_request", "The request is not valid.",
                validation.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()));
        }

        // --- Shop ---
        var shop = await db.Shops.AsNoTracking()
            .Where(s => s.Slug == query.ShopSlug)
            .Select(s => new { s.Id, s.TimeZone, s.SlotIntervalMinutes })
            .SingleOrDefaultAsync(cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", $"Shop '{query.ShopSlug}' was not found.");

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(shop.TimeZone);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var shopToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timeZone));

        if (query.LocalDate > shopToday.AddDays(MaxDaysAhead))
        {
            return Error.Validation("slots.date_too_far",
                $"Bookings can be made at most {MaxDaysAhead} days ahead.",
                new Dictionary<string, string[]>
                {
                    [nameof(query.LocalDate)] = [$"The date must be on or before {shopToday.AddDays(MaxDaysAhead):yyyy-MM-dd}."]
                });
        }

        // --- Service (must belong to this shop, active, in an active department) ---
        var service = await db.Services.AsNoTracking()
            .Where(s => s.Id == query.ServiceId
                        && s.IsActive
                        && s.Department.IsActive
                        && s.Department.ShopId == shop.Id)
            .Select(s => new { s.Id, s.DurationMinutes, s.BufferAfterMinutes })
            .SingleOrDefaultAsync(cancellationToken);
        if (service is null)
            return Error.NotFound("service.not_found", $"Service {query.ServiceId} was not found.");

        // --- Candidate staff: active, in this shop, offering the service (optionally one person) ---
        var staffQuery = db.Staff.AsNoTracking()
            .Where(st => st.ShopId == shop.Id
                         && st.IsActive
                         && st.Services.Any(sv => sv.Id == service.Id));
        if (query.StaffId is { } staffId)
            staffQuery = staffQuery.Where(st => st.Id == staffId);

        var staff = await staffQuery
            .OrderBy(st => st.Id)
            .Select(st => new { st.Id, st.DisplayName, st.Color })
            .ToListAsync(cancellationToken);

        if (query.StaffId is not null && staff.Count == 0)
        {
            return Error.NotFound("staff.not_found",
                $"Staff member {query.StaffId} was not found or does not offer this service.");
        }

        var emptyResult = new GetAvailableSlotsResult(
            query.ShopSlug, service.Id, query.LocalDate, shop.TimeZone,
            staff.Select(st => new StaffAvailability(st.Id, st.DisplayName, st.Color, [])).ToList(), []);

        // Nothing can be booked in the past; skip the remaining queries.
        if (query.LocalDate < shopToday || staff.Count == 0)
            return emptyResult;

        var staffIds = staff.Select(st => st.Id).ToList();
        var dayOfWeek = query.LocalDate.DayOfWeek;

        // The local day as a UTC range (23 or 25 hours long on DST switch days).
        var dayStartUtc = TimeZoneInfo.ConvertTimeToUtc(query.LocalDate.ToDateTime(TimeOnly.MinValue), timeZone);
        var dayEndUtc = TimeZoneInfo.ConvertTimeToUtc(query.LocalDate.AddDays(1).ToDateTime(TimeOnly.MinValue), timeZone);

        // --- Shop opening hours for that weekday ---
        var opening = await db.OpeningHours.AsNoTracking()
            .Where(o => o.ShopId == shop.Id && o.DayOfWeek == dayOfWeek)
            .Select(o => new LocalTimeRange(o.OpenTime, o.CloseTime))
            .ToListAsync(cancellationToken);
        if (opening.Count == 0)
            return emptyResult;

        // --- Working hours of the candidates for that weekday ---
        var workingHours = await db.WorkingHours.AsNoTracking()
            .Where(w => staffIds.Contains(w.StaffId) && w.DayOfWeek == dayOfWeek)
            .Select(w => new { w.StaffId, w.StartTime, w.EndTime })
            .ToListAsync(cancellationToken);

        // --- Time off overlapping that day (can be long, e.g. a holiday week) ---
        var timeOff = await db.TimeOffs.AsNoTracking()
            .Where(t => staffIds.Contains(t.StaffId) && t.StartUtc < dayEndUtc && t.EndUtc > dayStartUtc)
            .Select(t => new { t.StaffId, t.StartUtc, t.EndUtc })
            .ToListAsync(cancellationToken);

        // --- Appointments that can touch that day, cancelled ones excluded ---
        // Filtering on StartUtc only (from one day earlier) lets SQL Server seek the (StaffId, StartUtc)
        // index; it also catches an appointment late the evening before whose buffer runs past midnight.
        var searchFromUtc = dayStartUtc.AddDays(-1);
        var appointments = await db.Appointments.AsNoTracking()
            .Where(a => staffIds.Contains(a.StaffId)
                        && a.Status != AppointmentStatus.Cancelled
                        && a.StartUtc >= searchFromUtc
                        && a.StartUtc < dayEndUtc)
            .Select(a => new { a.StaffId, a.StartUtc, a.EndUtc, a.Service.BufferAfterMinutes })
            .ToListAsync(cancellationToken);

        // --- Run the calculator per staff member ---
        var perStaff = new List<StaffAvailability>(staff.Count);
        foreach (var member in staff)
        {
            var slots = SlotCalculator.FindSlots(new SlotRequest
            {
                LocalDate = query.LocalDate,
                TimeZoneId = shop.TimeZone,
                OpeningHours = opening,
                WorkingHours = workingHours
                    .Where(w => w.StaffId == member.Id)
                    .Select(w => new LocalTimeRange(w.StartTime, w.EndTime))
                    .ToList(),
                TimeOff = timeOff
                    .Where(t => t.StaffId == member.Id)
                    .Select(t => new UtcRange(t.StartUtc, t.EndUtc))
                    .ToList(),
                Appointments = appointments
                    .Where(a => a.StaffId == member.Id)
                    .Select(a => new BookedAppointment(a.StartUtc, a.EndUtc, a.BufferAfterMinutes))
                    .ToList(),
                DurationMinutes = service.DurationMinutes,
                BufferAfterMinutes = service.BufferAfterMinutes,
                SlotIntervalMinutes = shop.SlotIntervalMinutes,
                NowUtc = nowUtc,
                MinimumLeadMinutes = MinimumLeadMinutes
            });

            perStaff.Add(new StaffAvailability(
                member.Id, member.DisplayName, member.Color,
                slots.Select(s => new SlotTime(s.StartUtc, s.StartLocal)).ToList()));
        }

        // --- Merge: one entry per start time, listing everyone free then ---
        var merged = perStaff
            .SelectMany(p => p.Slots.Select(s => (Slot: s, p.StaffId)))
            .GroupBy(x => x.Slot.StartUtc)
            .OrderBy(g => g.Key)
            .Select(g => new MergedSlot(
                g.Key,
                g.First().Slot.StartLocal,
                g.Select(x => x.StaffId).Order().ToList()))
            .ToList();

        return emptyResult with { Staff = perStaff, Slots = merged };
    }
}
