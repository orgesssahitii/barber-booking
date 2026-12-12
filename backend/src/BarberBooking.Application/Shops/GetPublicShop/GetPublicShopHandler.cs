using BarberBooking.Application.Common;
using BarberBooking.Application.Media;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Shops.GetPublicShop;

/// <summary>
/// Shop info for the public site: active departments (by SortOrder) with their active services that are
/// shown on the website, and their active staff. One projection; EF runs it as a few simple SQL queries
/// (split queries are the default, see Infrastructure) so the collections don't multiply each other's rows.
/// </summary>
public sealed class GetPublicShopHandler(IApplicationDbContext db, ShopResolver shops, ShopBranding branding)
{
    public async Task<Result<PublicShopDto>> HandleAsync(string slug, CancellationToken cancellationToken = default)
    {
        // First the shop from the slug: the departments, services and staff below are tenant-filtered.
        var shopId = await shops.UseShopAsync(slug, cancellationToken);
        if (shopId is null)
            return Error.NotFound("shop.not_found", $"Shop '{slug}' was not found.");

        var shop = await db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new PublicShopDto(
                s.Slug,
                s.Name,
                s.TimeZone,
                s.Phone,
                s.Email,
                s.Address,
                s.Latitude,
                s.Longitude,
                s.DescriptionSq,
                s.DescriptionEn,
                s.InstagramUrl,
                s.FacebookUrl,
                s.TikTokUrl,
                s.HeroImageUrl,
                s.OpeningHours
                    .OrderBy(o => o.DayOfWeek).ThenBy(o => o.OpenTime)
                    .Select(o => new PublicOpeningHoursDto(o.DayOfWeek, o.OpenTime, o.CloseTime))
                    .ToList(),
                s.Departments
                    .Where(d => d.IsActive)
                    .OrderBy(d => d.SortOrder)
                    .Select(d => new PublicDepartmentDto(
                        d.Id,
                        d.Name,
                        d.NameEn,
                        d.SortOrder,
                        d.Services
                            .Where(sv => sv.IsActive && sv.ShowOnWebsite)
                            .OrderBy(sv => sv.Id)
                            .Select(sv => new PublicServiceDto(
                                sv.Id, sv.Name, sv.NameEn, sv.Description, sv.DescriptionEn, sv.DurationMinutes, sv.Price,
                                sv.Staff.Where(st => st.IsActive).OrderBy(st => st.Id).Select(st => st.Id).ToList()))
                            .ToList(),
                        d.Staff
                            .Where(st => st.IsActive)
                            .OrderBy(st => st.Id)
                            .Select(st => new PublicStaffDto(st.Id, st.DisplayName, st.Color))
                            .ToList()))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

        if (shop is null)
            return Error.NotFound("shop.not_found", $"Shop '{slug}' was not found.");

        var images = await branding.GetAsync(shopId.Value, cancellationToken);
        return shop with
        {
            Logo = PublicImageDto.From(images.Logo),
            LogoMark = PublicImageDto.From(images.LogoMark),
            Hero = PublicImageDto.From(images.Hero),
        };
    }
}
