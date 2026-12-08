using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Calendar.GetCalendarSetup;

public sealed record CalendarSetupDto(
    CalendarShopDto Shop,
    IReadOnlyList<CalendarOpeningHoursDto> OpeningHours,
    IReadOnlyList<CalendarDepartmentDto> Departments,
    IReadOnlyList<CalendarServiceDto> Services,
    IReadOnlyList<CalendarStaffDto> Staff);

public sealed record CalendarShopDto(int Id, string Name, string Slug, string TimeZone, int SlotIntervalMinutes, string? Phone);

public sealed record CalendarOpeningHoursDto(DayOfWeek DayOfWeek, TimeOnly OpenTime, TimeOnly CloseTime);

public sealed record CalendarDepartmentDto(int Id, string Name, string? NameEn, int SortOrder);

public sealed record CalendarServiceDto(
    int Id, int DepartmentId, string Name, string? NameEn, int DurationMinutes, int BufferAfterMinutes, decimal Price);

public sealed record CalendarWorkingHoursDto(DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime);

public sealed record CalendarStaffDto(
    int Id,
    string DisplayName,
    StaffRole Role,
    string Color,
    IReadOnlyList<int> DepartmentIds,
    IReadOnlyList<int> ServiceIds,
    IReadOnlyList<CalendarWorkingHoursDto> WorkingHours);

/// <summary>
/// Everything the dashboard needs to draw the calendar, loaded once: the shop's clock settings, opening hours,
/// active departments, services and staff (with their shifts and what they offer). The tenant filter limits
/// every set to the user's shop; the shop row itself is selected by the login's shop id.
/// </summary>
public sealed class GetCalendarSetupHandler(IApplicationDbContext db, ICurrentShop currentShop)
{
    public async Task<Result<CalendarSetupDto>> HandleAsync(CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.RequiredShopId();
        var shop = await db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new CalendarShopDto(s.Id, s.Name, s.Slug, s.TimeZone, s.SlotIntervalMinutes, s.Phone))
            .FirstOrDefaultAsync(cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", "Shop not found.");

        var openingHours = await db.OpeningHours.AsNoTracking()
            .OrderBy(o => o.DayOfWeek).ThenBy(o => o.OpenTime)
            .Select(o => new CalendarOpeningHoursDto(o.DayOfWeek, o.OpenTime, o.CloseTime))
            .ToListAsync(cancellationToken);

        var departments = await db.Departments.AsNoTracking()
            .Where(d => d.IsActive)
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Id)
            .Select(d => new CalendarDepartmentDto(d.Id, d.Name, d.NameEn, d.SortOrder))
            .ToListAsync(cancellationToken);

        var services = await db.Services.AsNoTracking()
            .Where(s => s.IsActive && s.Department.IsActive)
            .OrderBy(s => s.Department.SortOrder).ThenBy(s => s.Id)
            .Select(s => new CalendarServiceDto(s.Id, s.DepartmentId, s.Name, s.NameEn, s.DurationMinutes, s.BufferAfterMinutes, s.Price))
            .ToListAsync(cancellationToken);

        var staff = await db.Staff.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Id)
            .Select(s => new CalendarStaffDto(
                s.Id,
                s.DisplayName,
                s.Role,
                s.Color,
                s.Departments.Where(d => d.IsActive).OrderBy(d => d.SortOrder).Select(d => d.Id).ToList(),
                s.Services.Where(x => x.IsActive).OrderBy(x => x.Id).Select(x => x.Id).ToList(),
                s.WorkingHours.OrderBy(w => w.DayOfWeek).ThenBy(w => w.StartTime)
                    .Select(w => new CalendarWorkingHoursDto(w.DayOfWeek, w.StartTime, w.EndTime)).ToList()))
            .ToListAsync(cancellationToken);

        return new CalendarSetupDto(shop, openingHours, departments, services, staff);
    }
}
