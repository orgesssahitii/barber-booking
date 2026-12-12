using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Media;

/// <summary>The owner's uploaded logo, square icon and home-page photo; null = not uploaded (defaults apply).</summary>
public sealed record ShopBrandingDto(UploadedImageDto? Logo, UploadedImageDto? LogoMark, UploadedImageDto? Hero);

/// <summary>An uploaded image as the public site and booking widget see it (no ids or dates).</summary>
public sealed record PublicImageDto(string Url, string Srcset, int Width, int Height, string FallbackUrl, IReadOnlyList<ImageVariantDto> Variants)
{
    public static PublicImageDto? From(UploadedImageDto? image) =>
        image is null ? null : new(image.Url, image.Srcset, image.Width, image.Height, image.FallbackUrl, image.Variants);
}

/// <summary>
/// Reads a shop's uploaded brand images by an explicit shop id: the website, the dashboard page, the profile page
/// and the emails all ask here. Emails can be written by code where no shop is "current" (the tenant filter would
/// then hide every image), so this reads with the filter off and names the shop itself: one of the documented
/// bypasses, safe because the shop id is a condition of the query.
/// </summary>
public sealed class ShopBranding(IApplicationDbContext db, MediaUrls urls)
{
    public async Task<ShopBrandingDto> GetAsync(int shopId, CancellationToken cancellationToken = default)
    {
        var slots = await db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new { s.LogoImageId, s.LogoMarkImageId, s.HeroImageId })
            .SingleOrDefaultAsync(cancellationToken);
        if (slots is null)
            return new ShopBrandingDto(null, null, null);

        int?[] wanted = [slots.LogoImageId, slots.LogoMarkImageId, slots.HeroImageId];
        var ids = wanted.OfType<int>().ToList();
        var images = ids.Count == 0
            ? []
            : await db.UploadedImages.IgnoreQueryFilters([TenantFilter.Name]).AsNoTracking()
                .Where(i => i.ShopId == shopId && ids.Contains(i.Id))
                .ToListAsync(cancellationToken);

        UploadedImageDto? Find(int? id) => images.FirstOrDefault(i => i.Id == id) is { } image ? urls.Describe(image) : null;
        return new ShopBrandingDto(Find(slots.LogoImageId), Find(slots.LogoMarkImageId), Find(slots.HeroImageId));
    }
}

/// <summary>
/// Is an uploaded image still shown somewhere? Logo/icon/hero uploads are used once a Shop slot points at them.
/// Gallery uploads are never "unused": each is saved together with its gallery entry and deleted together with it.
/// </summary>
public static class ImageReferences
{
    public static IQueryable<UploadedImage> Unused(this IQueryable<UploadedImage> images, IApplicationDbContext db) =>
        images.Where(i => i.Purpose != ImagePurpose.Gallery
            && !db.Shops.Any(s => s.LogoImageId == i.Id || s.LogoMarkImageId == i.Id || s.HeroImageId == i.Id));
}
