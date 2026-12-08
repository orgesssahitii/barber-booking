using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Common;
using FluentValidation;

namespace BarberBooking.Application.Booking.GetAvailableSlots;

/// <summary>
/// Free start times for a service on a day, per staff member and merged ("anyone available").
/// Data loading and the SlotCalculator call live in <see cref="BookingSchedule"/>.
/// </summary>
public sealed class GetAvailableSlotsHandler(
    BookingSchedule schedule,
    IValidator<GetAvailableSlotsQuery> validator,
    TimeProvider clock)
{
    public async Task<Result<GetAvailableSlotsResult>> HandleAsync(
        GetAvailableSlotsQuery query, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("slots.invalid_request");

        var shop = await schedule.FindShopAsync(query.ShopSlug, cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", $"Shop '{query.ShopSlug}' was not found.");

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var lastDate = shop.Today(nowUtc).AddDays(BookingSchedule.MaxDaysAhead);
        if (query.LocalDate > lastDate)
        {
            return Error.Validation("slots.date_too_far",
                $"Bookings can be made at most {BookingSchedule.MaxDaysAhead} days ahead.",
                new Dictionary<string, string[]>
                {
                    [nameof(query.LocalDate)] = [$"The date must be on or before {lastDate:yyyy-MM-dd}."]
                });
        }

        var service = await schedule.FindServiceAsync(shop.Id, query.ServiceId, cancellationToken);
        if (service is null)
            return Error.NotFound("service.not_found", $"Service {query.ServiceId} was not found.");

        var staff = await schedule.FindStaffForServiceAsync(shop.Id, service.Id, query.StaffId, cancellationToken);
        if (query.StaffId is not null && staff.Count == 0)
        {
            return Error.NotFound("staff.not_found",
                $"Staff member {query.StaffId} was not found or does not offer this service.");
        }

        // Moving a booking: leave it out, so its own time (and what overlaps it) shows as free. An unknown or
        // unrelated token is ignored rather than reported: the list is then simply the normal one.
        var ignoreAppointmentId = string.IsNullOrEmpty(query.ManageToken)
            ? null
            : await schedule.FindBookedAppointmentIdAsync(shop.Id, service.Id, query.ManageToken, cancellationToken);

        var perStaffSchedule = await schedule.ComputeAsync(
            shop, service, staff.Select(st => st.Id).ToList(), query.LocalDate, nowUtc, ignoreAppointmentId, cancellationToken);

        return BuildResult(shop, service, query.LocalDate, staff, perStaffSchedule);
    }

    /// <summary>Per-staff slots plus the merged list (one entry per start time, listing everyone free then).</summary>
    public static GetAvailableSlotsResult BuildResult(
        ShopInfo shop,
        ServiceInfo service,
        DateOnly localDate,
        IReadOnlyList<StaffInfo> staff,
        IReadOnlyDictionary<int, StaffDaySchedule> schedules)
    {
        var perStaff = staff
            .Select(st => new StaffAvailability(
                st.Id, st.DisplayName, st.Color,
                schedules[st.Id].Slots.Select(s => new SlotTime(s.StartUtc, s.StartLocal)).ToList()))
            .ToList();

        var merged = perStaff
            .SelectMany(p => p.Slots.Select(s => (Slot: s, p.StaffId)))
            .GroupBy(x => x.Slot.StartUtc)
            .OrderBy(g => g.Key)
            .Select(g => new MergedSlot(g.Key, g.First().Slot.StartLocal, g.Select(x => x.StaffId).Order().ToList()))
            .ToList();

        return new GetAvailableSlotsResult(shop.Slug, service.Id, localDate, shop.TimeZoneId, perStaff, merged);
    }
}
