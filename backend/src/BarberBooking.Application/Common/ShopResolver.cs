using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Common;

/// <summary>Public requests: finds the shop named in the URL and makes it the request's shop.</summary>
public sealed class ShopResolver(IApplicationDbContext db, ICurrentShop currentShop)
{
    /// <summary>The shop's id, or null when no shop has this slug. Shops themselves are not filtered: they are the directory of tenants.</summary>
    public async Task<int?> UseShopAsync(string slug, CancellationToken cancellationToken)
    {
        var shopId = await db.Shops.AsNoTracking()
            .Where(s => s.Slug == slug)
            .Select(s => (int?)s.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (shopId is { } id)
            currentShop.Use(id);
        return shopId;
    }
}
