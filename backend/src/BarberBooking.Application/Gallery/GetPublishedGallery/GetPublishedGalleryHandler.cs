using BarberBooking.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Gallery.GetPublishedGallery;

public sealed record GalleryImageDto(int Id, string Url, string? Caption, string? CaptionEn, int? DepartmentId);

/// <summary>Published gallery images of a shop in display order; optionally only the first few.</summary>
public sealed class GetPublishedGalleryHandler(IApplicationDbContext db, ShopResolver shops)
{
    public async Task<IReadOnlyList<GalleryImageDto>> HandleAsync(
        string shopSlug, int? take = null, CancellationToken cancellationToken = default)
    {
        if (await shops.UseShopAsync(shopSlug, cancellationToken) is null)
            return [];

        // Tenant filter: only this shop's images.
        var query = db.GalleryImages.AsNoTracking()
            .Where(g => g.IsPublished)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Id)
            .Select(g => new GalleryImageDto(g.Id, g.Url, g.Caption, g.CaptionEn, g.DepartmentId));

        if (take is { } count)
            query = query.Take(count);

        return await query.ToListAsync(cancellationToken);
    }
}
