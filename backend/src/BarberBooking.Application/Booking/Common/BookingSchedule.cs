using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Booking.Common;

public sealed record ShopInfo(int Id, string Slug, string Name, string TimeZoneId, int SlotIntervalMinutes, int CancellationCutoffHours)
{
    public TimeZoneInfo TimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    public DateOnly Today(DateTime nowUtc) => ShopTime.LocalDate(nowUtc, TimeZone);
}

public sealed record ServiceInfo(
    int Id, string Name, string? NameEn, int DurationMinutes, int BufferAfterMinutes, decimal Price);

public sealed record StaffInfo(int Id, string DisplayName, string Color);

/// <summary>One staff member's free start times on a day, plus how many appointments they already have.</summary>
public sealed record StaffDaySchedule(IReadOnlyList<AvailableSlot> Slots, int AppointmentCount);

/// <summary>
/// Shared booking rules and the data loading for the SlotCalculator. Used by the slots query and by
/// every command that books or moves an appointment, so all of them see availability the same way.
/// </summary>
public sealed class BookingSchedule(IApplicationDbContext db, ICurrentShop currentShop)
{
    public const int MaxDaysAhead = 28;
    public const int MinimumLeadMinutes = 60;

    /// <summary>Public requests: the shop named in the URL, which also becomes the request's shop (query filters).</summary>
    public async Task<ShopInfo?> FindShopAsync(string slug, CancellationToken cancellationToken)
    {
        var shop = await db.Shops.AsNoTracking()
            .Where(s => s.Slug == slug)
            .Select(s => new ShopInfo(s.Id, s.Slug, s.Name, s.TimeZone, s.SlotIntervalMinutes, s.CancellationCutoffHours))
            .SingleOrDefaultAsync(cancellationToken);
        if (shop is not null)
            currentShop.Use(shop.Id);
        return shop;
    }

    public Task<ShopInfo?> FindShopAsync(int shopId, CancellationToken cancellationToken) =>
        db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new ShopInfo(s.Id, s.Slug, s.Name, s.TimeZone, s.SlotIntervalMinutes, s.CancellationCutoffHours))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Rules for a requested start (booking or reschedule): the wall-clock time must exist in the shop's
    /// zone, match the sent offset (if any), lie in the future and at most MaxDaysAhead days ahead.
    /// Returns null when fine. Errors are reported on <paramref name="field"/>.
    /// </summary>
    public static Error? CheckStartTime(
        DateTime startLocal, TimeSpan? startOffset, ShopInfo shop, DateTime nowUtc, string field, out DateTime startUtc)
    {
        startUtc = ShopTime.ToUtc(startLocal, shop.TimeZone);
        var actual = ShopTime.ToLocal(startUtc, shop.TimeZone);

        if (actual.DateTime != startLocal)
            return Invalid("booking.start_does_not_exist", "This time does not exist in the shop's time zone (clock change).");

        if (startOffset is { } offset && offset != actual.Offset)
            return Invalid("booking.start_offset_mismatch",
                $"The time must be the shop's local time (UTC{actual.Offset:\\+hh\\:mm} on that day).");

        if (startUtc <= nowUtc)
            return Invalid("booking.start_in_past", "The start time must be in the future.");

        var lastDate = shop.Today(nowUtc).AddDays(MaxDaysAhead);
        if (DateOnly.FromDateTime(startLocal) > lastDate)
            return Invalid("booking.start_too_far", $"Bookings can be made at most {MaxDaysAhead} days ahead (until {lastDate:yyyy-MM-dd}).");

        return null;

        Error Invalid(string code, string message) =>
            Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });
    }

    /// <summary>The last moment a customer may cancel or reschedule online.</summary>
    public static DateTime ChangeDeadlineUtc(DateTime startUtc, ShopInfo shop) =>
        DateTime.SpecifyKind(startUtc, DateTimeKind.Utc).AddHours(-shop.CancellationCutoffHours);

    /// <summary>An active service of this shop, in an active department.</summary>
    public Task<ServiceInfo?> FindServiceAsync(int shopId, int serviceId, CancellationToken cancellationToken) =>
        db.Services.AsNoTracking()
            .Where(s => s.Id == serviceId && s.IsActive && s.Department.IsActive && s.Department.ShopId == shopId)
            .Select(s => new ServiceInfo(s.Id, s.Name, s.NameEn, s.DurationMinutes, s.BufferAfterMinutes, s.Price))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Active staff of this shop who offer the service; optionally only one person. Ordered by Id.</summary>
    public Task<List<StaffInfo>> FindStaffForServiceAsync(
        int shopId, int serviceId, int? staffId, CancellationToken cancellationToken)
    {
        var query = db.Staff.AsNoTracking()
            .Where(st => st.ShopId == shopId && st.IsActive && st.Services.Any(sv => sv.Id == serviceId));
        if (staffId is { } id)
            query = query.Where(st => st.Id == id);

        return query
            .OrderBy(st => st.Id)
            .Select(st => new StaffInfo(st.Id, st.DisplayName, st.Color))
            .ToListAsync(cancellationToken);
    }

    /// <summary>The Id of a Booked appointment of this shop and service with this manage token, or null.</summary>
    public Task<int?> FindBookedAppointmentIdAsync(
        int shopId, int serviceId, string manageToken, CancellationToken cancellationToken) =>
        db.Appointments.AsNoTracking()
            .Where(a => a.ManageToken == manageToken && a.ShopId == shopId && a.ServiceId == serviceId
                && a.Status == AppointmentStatus.Booked)
            .Select(a => (int?)a.Id)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Free start times per staff member for one local date. Loads only that day's data (small no-tracking
    /// projections). <paramref name="ignoreAppointmentId"/> leaves one appointment out, so a booking being
    /// rescheduled does not block its own time.
    /// </summary>
    public async Task<Dictionary<int, StaffDaySchedule>> ComputeAsync(
        ShopInfo shop,
        ServiceInfo service,
        IReadOnlyCollection<int> staffIds,
        DateOnly localDate,
        DateTime nowUtc,
        int? ignoreAppointmentId,
        CancellationToken cancellationToken)
    {
        var empty = staffIds.ToDictionary(id => id, _ => new StaffDaySchedule([], 0));
        if (staffIds.Count == 0 || localDate < shop.Today(nowUtc))
            return empty;

        var dayOfWeek = localDate.DayOfWeek;
        var day = ShopTime.DayInUtc(localDate, shop.TimeZone);

        var opening = await db.OpeningHours.AsNoTracking()
            .Where(o => o.ShopId == shop.Id && o.DayOfWeek == dayOfWeek)
            .Select(o => new LocalTimeRange(o.OpenTime, o.CloseTime))
            .ToListAsync(cancellationToken);
        if (opening.Count == 0)
            return empty;

        var workingHours = await db.WorkingHours.AsNoTracking()
            .Where(w => staffIds.Contains(w.StaffId) && w.DayOfWeek == dayOfWeek)
            .Select(w => new { w.StaffId, w.StartTime, w.EndTime })
            .ToListAsync(cancellationToken);

        // Time off overlapping that day (can be long, e.g. a holiday week).
        var timeOff = await db.TimeOffs.AsNoTracking()
            .Where(t => staffIds.Contains(t.StaffId) && t.StartUtc < day.EndUtc && t.EndUtc > day.StartUtc)
            .Select(t => new { t.StaffId, t.StartUtc, t.EndUtc })
            .ToListAsync(cancellationToken);

        // Appointments that can touch that day, cancelled ones excluded. Filtering on StartUtc only (from one
        // day earlier) lets SQL Server seek the (StaffId, StartUtc) index; it also catches an appointment late
        // the evening before whose buffer runs past midnight.
        var searchFromUtc = day.StartUtc.AddDays(-1);
        var appointments = await db.Appointments.AsNoTracking()
            .Where(a => staffIds.Contains(a.StaffId)
                        && a.Status != AppointmentStatus.Cancelled
                        && a.StartUtc >= searchFromUtc
                        && a.StartUtc < day.EndUtc
                        && a.Id != ignoreAppointmentId)
            .Select(a => new { a.StaffId, a.StartUtc, a.EndUtc, a.Service.BufferAfterMinutes })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, StaffDaySchedule>(staffIds.Count);
        foreach (var staffId in staffIds)
        {
            var own = appointments.Where(a => a.StaffId == staffId).ToList();
            var slots = SlotCalculator.FindSlots(new SlotRequest
            {
                LocalDate = localDate,
                TimeZoneId = shop.TimeZoneId,
                OpeningHours = opening,
                WorkingHours = workingHours
                    .Where(w => w.StaffId == staffId)
                    .Select(w => new LocalTimeRange(w.StartTime, w.EndTime))
                    .ToList(),
                TimeOff = timeOff
                    .Where(t => t.StaffId == staffId)
                    .Select(t => new UtcRange(t.StartUtc, t.EndUtc))
                    .ToList(),
                Appointments = own.Select(a => new BookedAppointment(a.StartUtc, a.EndUtc, a.BufferAfterMinutes)).ToList(),
                DurationMinutes = service.DurationMinutes,
                BufferAfterMinutes = service.BufferAfterMinutes,
                SlotIntervalMinutes = shop.SlotIntervalMinutes,
                NowUtc = nowUtc,
                MinimumLeadMinutes = MinimumLeadMinutes
            });

            var countThatDay = own.Count(a => a.StartUtc >= day.StartUtc);
            result[staffId] = new StaffDaySchedule(slots, countThatDay);
        }

        return result;
    }
}
