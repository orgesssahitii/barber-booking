using BarberBooking.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.GetShopSettings;

public sealed record OpeningHoursDto(DayOfWeek DayOfWeek, TimeOnly OpenTime, TimeOnly CloseTime);

public sealed record ShopSettingsDto(
    int Id,
    string Name,
    string Slug,
    string TimeZone,
    int SlotIntervalMinutes,
    int CancellationCutoffHours,
    int ReminderHours,
    bool NotifyMeOfOnlineBookings,   // the logged-in owner's own choice
    string? Phone,
    string? Email,
    string? Address,
    IReadOnlyList<OpeningHoursDto> OpeningHours);

/// <summary>The shop's settings for the Owner's settings screen.</summary>
public sealed class GetShopSettingsHandler(IApplicationDbContext db, ICurrentShop currentShop, ICurrentUser currentUser)
{
    public async Task<Result<ShopSettingsDto>> HandleAsync(CancellationToken cancellationToken = default)
    {
        // Shops are not tenant-filtered (they are the tenants): select the user's own shop explicitly.
        var shopId = currentShop.RequiredShopId();
        var shop = await db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new { s.Id, s.Name, s.Slug, s.TimeZone, s.SlotIntervalMinutes, s.CancellationCutoffHours, s.ReminderHours, s.Phone, s.Email, s.Address })
            .FirstOrDefaultAsync(cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", "Shop not found.");

        var hours = await db.OpeningHours.AsNoTracking()
            .OrderBy(o => o.DayOfWeek).ThenBy(o => o.OpenTime)
            .Select(o => new OpeningHoursDto(o.DayOfWeek, o.OpenTime, o.CloseTime))
            .ToListAsync(cancellationToken);

        var me = await CurrentStaffQuery(db, currentUser).AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        return new ShopSettingsDto(shop.Id, shop.Name, shop.Slug, shop.TimeZone, shop.SlotIntervalMinutes,
            shop.CancellationCutoffHours, shop.ReminderHours, me?.NotifyOfOnlineBookings ?? false,
            shop.Phone, shop.Email, shop.Address, hours);
    }

    /// <summary>The logged-in person's staff row (tenant-filtered, so only in their own shop).</summary>
    internal static IQueryable<Domain.Entities.Staff> CurrentStaffQuery(IApplicationDbContext db, ICurrentUser currentUser)
    {
        var userId = int.TryParse(currentUser.UserId, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : (int?)null;
        return db.Staff.Where(s => userId != null && s.UserId == userId);
    }
}
