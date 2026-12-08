using BarberBooking.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.GetShopSettings;

public sealed record ShopSettingsDto(
    int Id,
    string Name,
    string Slug,
    string TimeZone,
    int SlotIntervalMinutes,
    int CancellationCutoffHours,
    string? Phone,
    string? Email,
    string? Address);

/// <summary>The shop's settings for the Owner's settings screen (editing comes with the settings part).</summary>
public sealed class GetShopSettingsHandler(IApplicationDbContext db, ICurrentShop currentShop)
{
    public async Task<Result<ShopSettingsDto>> HandleAsync(CancellationToken cancellationToken = default)
    {
        // Shops are not tenant-filtered (they are the tenants): select the user's own shop explicitly.
        var shopId = currentShop.RequiredShopId();
        var settings = await db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new ShopSettingsDto(s.Id, s.Name, s.Slug, s.TimeZone, s.SlotIntervalMinutes,
                s.CancellationCutoffHours, s.Phone, s.Email, s.Address))
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
            return Error.NotFound("shop.not_found", "Shop not found.");
        return settings;
    }
}
