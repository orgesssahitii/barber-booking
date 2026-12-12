using BarberBooking.Application.Common;
using BarberBooking.Application.Media;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.Profile;

/// <summary>The three image places of the shop profile. Each takes images uploaded for that purpose only.</summary>
public enum ShopImageSlot
{
    Logo,
    LogoMark,
    Hero,
}

/// <summary>
/// Puts an uploaded image in a slot (logo, square icon, home-page photo) or empties the slot. The image it
/// replaces is deleted: its row in the same save (audited), its files right after. Order matters: the row goes
/// first, so a failed file delete leaves an unused file behind, never a page pointing at a missing image.
/// </summary>
public sealed class ShopImagesHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    ShopBranding branding,
    ImageUploads uploads,
    ICalendarNotifier notifier)
{
    public static ImagePurpose PurposeOf(ShopImageSlot slot) => slot switch
    {
        ShopImageSlot.Logo => ImagePurpose.Logo,
        ShopImageSlot.LogoMark => ImagePurpose.LogoMark,
        _ => ImagePurpose.Hero,
    };

    public Task<ShopBrandingDto> GetAsync(CancellationToken cancellationToken = default) =>
        branding.GetAsync(currentShop.RequiredShopId(), cancellationToken);

    public async Task<Result<ShopBrandingDto>> SetAsync(ShopImageSlot slot, int imageId, CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.RequiredShopId();
        var shop = await db.Shops.SingleAsync(s => s.Id == shopId, cancellationToken);
        // Tenant-filtered: an image of another shop is "not found".
        var image = await db.UploadedImages.SingleOrDefaultAsync(i => i.Id == imageId, cancellationToken);
        if (image is null)
            return Error.NotFound("image.not_found", "Image not found.");
        if (image.Purpose != PurposeOf(slot))
            return SettingsChanges.FieldError("image.wrong_purpose", "imageId", $"This image was uploaded as {image.Purpose}, not {PurposeOf(slot)}.");

        return await ReplaceAsync(shop, slot, image, cancellationToken);
    }

    public async Task<Result<ShopBrandingDto>> RemoveAsync(ShopImageSlot slot, CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.RequiredShopId();
        var shop = await db.Shops.SingleAsync(s => s.Id == shopId, cancellationToken);
        return await ReplaceAsync(shop, slot, null, cancellationToken);
    }

    private async Task<Result<ShopBrandingDto>> ReplaceAsync(Shop shop, ShopImageSlot slot, UploadedImage? image, CancellationToken cancellationToken)
    {
        var oldId = slot switch
        {
            ShopImageSlot.Logo => shop.LogoImageId,
            ShopImageSlot.LogoMark => shop.LogoMarkImageId,
            _ => shop.HeroImageId,
        };
        if (oldId == image?.Id)
            return await branding.GetAsync(shop.Id, cancellationToken);

        switch (slot)
        {
            case ShopImageSlot.Logo: shop.LogoImageId = image?.Id; break;
            case ShopImageSlot.LogoMark: shop.LogoMarkImageId = image?.Id; break;
            default: shop.HeroImageId = image?.Id; break;
        }

        var old = oldId is null ? null : await db.UploadedImages.SingleOrDefaultAsync(i => i.Id == oldId, cancellationToken);
        if (old is not null)
            db.UploadedImages.Remove(old);

        await db.SaveChangesAsync(cancellationToken);
        if (old is not null)
            await uploads.DeleteFilesAsync(old);
        // The dashboard's top bar shows the logo: open dashboards hear about it (they pick it up on reload).
        await notifier.NotifySetupChangedAsync(shop.Id, cancellationToken);

        return await branding.GetAsync(shop.Id, cancellationToken);
    }
}
