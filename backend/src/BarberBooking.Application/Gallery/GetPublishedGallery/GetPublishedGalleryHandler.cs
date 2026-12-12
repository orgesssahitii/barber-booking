using BarberBooking.Application.Common;
using BarberBooking.Application.Media;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Gallery.GetPublishedGallery;

/// <summary>
/// A published photo. Url = the largest WebP of an upload, or the static file (placeholders); Image = the
/// upload's sizes for srcset (null for static files).
/// </summary>
public sealed record GalleryImageDto(int Id, string Url, string? Caption, string? CaptionEn, int? DepartmentId, PublicImageDto? Image = null);

/// <summary>Published gallery images of a shop in display order; optionally only the first few or one department.</summary>
public sealed class GetPublishedGalleryHandler(IApplicationDbContext db, ShopResolver shops, MediaUrls urls)
{
    public async Task<IReadOnlyList<GalleryImageDto>> HandleAsync(
        string shopSlug, int? take = null, CancellationToken cancellationToken = default, int? departmentId = null)
    {
        if (await shops.UseShopAsync(shopSlug, cancellationToken) is null)
            return [];

        // Tenant filter: only this shop's images.
        var query = db.GalleryImages.AsNoTracking()
            .Include(g => g.UploadedImage)
            .Where(g => g.IsPublished);
        if (departmentId is { } department)
            query = query.Where(g => g.DepartmentId == department);
        query = query.OrderBy(g => g.SortOrder).ThenBy(g => g.Id);
        if (take is { } count)
            query = query.Take(count);

        var rows = await query.ToListAsync(cancellationToken);
        return rows.Select(g =>
        {
            var image = g.UploadedImage is null ? null : PublicImageDto.From(urls.Describe(g.UploadedImage));
            return new GalleryImageDto(g.Id, image?.Url ?? g.Url ?? "", g.Caption, g.CaptionEn, g.DepartmentId, image);
        }).ToList();
    }

    /// <summary>Departments that have published photos (for the Men/Women filter).</summary>
    public async Task<IReadOnlyList<int>> DepartmentsWithPhotosAsync(string shopSlug, CancellationToken cancellationToken = default)
    {
        if (await shops.UseShopAsync(shopSlug, cancellationToken) is null)
            return [];
        return await db.GalleryImages.AsNoTracking()
            .Where(g => g.IsPublished && g.DepartmentId != null)
            .Select(g => g.DepartmentId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}
