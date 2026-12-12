using BarberBooking.Application.Common;
using BarberBooking.Domain.Customers;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.Profile;

/// <summary>What the website, the emails and search engines show about the shop. Latitude/Longitude null = no map.</summary>
public sealed record ShopProfileDto(
    string Name,
    string? Phone,
    string? Email,
    string? Address,
    string? DescriptionSq,
    string? DescriptionEn,
    string? InstagramUrl,
    string? FacebookUrl,
    string? TikTokUrl,
    double? Latitude,
    double? Longitude);

/// <summary>
/// The whole profile at once (one form): an empty optional field clears it. MapLocation = what the owner pasted
/// (coordinates or a Google Maps link, see <see cref="MapLocation"/>); empty = remove the map.
/// </summary>
public sealed record UpdateShopProfileCommand(
    string? Name,
    string? Phone,
    string? Email,
    string? Address,
    string? DescriptionSq,
    string? DescriptionEn,
    string? InstagramUrl,
    string? FacebookUrl,
    string? TikTokUrl,
    string? MapLocation);

public sealed class UpdateShopProfileCommandValidator : AbstractValidator<UpdateShopProfileCommand>
{
    // Lengths = the database columns (ShopConfiguration).
    public const int MaxName = 200;
    public const int MaxPhone = 30;
    public const int MaxEmail = 256;
    public const int MaxAddress = 300;
    public const int MaxDescription = 2000;

    public UpdateShopProfileCommandValidator()
    {
        RuleFor(c => (c.Name ?? "").Trim()).NotEmpty().MaximumLength(MaxName).OverridePropertyName("name");

        // Shown as typed ("+383 48 100 040"); it must still be a number a phone can call (tel: link).
        RuleFor(c => c.Phone)
            .Must(p => p!.Trim().Length <= MaxPhone && PhoneNumbers.TryNormalize(p, out _))
            .WithMessage("Enter a phone number such as +383 48 100 040 or 048 100 040.")
            .When(c => !string.IsNullOrWhiteSpace(c.Phone))
            .OverridePropertyName("phone");

        RuleFor(c => c.Email!.Trim()).EmailAddress().MaximumLength(MaxEmail)
            .When(c => !string.IsNullOrWhiteSpace(c.Email))
            .OverridePropertyName("email");

        RuleFor(c => c.Address!.Trim()).MaximumLength(MaxAddress)
            .When(c => !string.IsNullOrWhiteSpace(c.Address))
            .OverridePropertyName("address");
        RuleFor(c => c.DescriptionSq!.Trim()).MaximumLength(MaxDescription)
            .When(c => !string.IsNullOrWhiteSpace(c.DescriptionSq))
            .OverridePropertyName("descriptionSq");
        RuleFor(c => c.DescriptionEn!.Trim()).MaximumLength(MaxDescription)
            .When(c => !string.IsNullOrWhiteSpace(c.DescriptionEn))
            .OverridePropertyName("descriptionEn");

        SocialRule(c => c.InstagramUrl, SocialLinks.InstagramHosts, "instagramUrl", "an Instagram");
        SocialRule(c => c.FacebookUrl, SocialLinks.FacebookHosts, "facebookUrl", "a Facebook");
        SocialRule(c => c.TikTokUrl, SocialLinks.TikTokHosts, "tikTokUrl", "a TikTok");

        RuleFor(c => c.MapLocation)
            .Must(text => MapLocation.Parse(text).Status is MapLocationStatus.Empty or MapLocationStatus.Found)
            .WithMessage(c => MapLocation.Parse(c.MapLocation).Status switch
            {
                MapLocationStatus.ShortLink => "Short links (maps.app.goo.gl) cannot be read: open it and copy the long address, or paste the coordinates.",
                MapLocationStatus.NotGoogleMaps => "Paste a Google Maps link or coordinates such as 42.6629, 21.1655.",
                _ => "No coordinates found. Paste coordinates such as 42.6629, 21.1655 or a Google Maps link with the pin.",
            })
            .OverridePropertyName("mapLocation");
    }

    private void SocialRule(System.Linq.Expressions.Expression<Func<UpdateShopProfileCommand, string?>> link,
        string[] hosts, string field, string network)
    {
        RuleFor(link)
            .Must(url => string.IsNullOrWhiteSpace(url) || SocialLinks.Normalize(url, hosts) is not null)
            .WithMessage($"Enter the https:// address of {network} page.")
            .OverridePropertyName(field);
    }
}

/// <summary>
/// The owner's shop profile. Reads and writes the user's own shop only (Shop is the tenant directory and not
/// filtered: the id comes from the login, never from the request). The Shop row is audited (AuditLog), so every
/// change keeps its old and new values. Last save wins: two owners editing at the same moment is not worth a
/// conflict screen for these fields.
/// </summary>
public sealed class ShopProfileHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    IValidator<UpdateShopProfileCommand> validator,
    ICalendarNotifier notifier)
{
    public async Task<Result<ShopProfileDto>> GetAsync(CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.RequiredShopId();
        var profile = await db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new ShopProfileDto(s.Name, s.Phone, s.Email, s.Address, s.DescriptionSq, s.DescriptionEn,
                s.InstagramUrl, s.FacebookUrl, s.TikTokUrl, s.Latitude, s.Longitude))
            .FirstOrDefaultAsync(cancellationToken);
        return profile is null ? Error.NotFound("shop.not_found", "Shop not found.") : profile;
    }

    public async Task<Result<ShopProfileDto>> UpdateAsync(UpdateShopProfileCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("profile.invalid");

        var shopId = currentShop.RequiredShopId();
        var shop = await db.Shops.SingleOrDefaultAsync(s => s.Id == shopId, cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", "Shop not found.");

        var location = MapLocation.Parse(command.MapLocation);
        shop.Name = command.Name!.Trim();
        shop.Phone = SettingsChanges.Clean(command.Phone);
        shop.Email = SettingsChanges.Clean(command.Email);
        shop.Address = SettingsChanges.Clean(command.Address);
        shop.DescriptionSq = SettingsChanges.Clean(command.DescriptionSq);
        shop.DescriptionEn = SettingsChanges.Clean(command.DescriptionEn);
        shop.InstagramUrl = SocialLinks.Normalize(command.InstagramUrl, SocialLinks.InstagramHosts);
        shop.FacebookUrl = SocialLinks.Normalize(command.FacebookUrl, SocialLinks.FacebookHosts);
        shop.TikTokUrl = SocialLinks.Normalize(command.TikTokUrl, SocialLinks.TikTokHosts);
        shop.Latitude = location.Latitude;
        shop.Longitude = location.Longitude;

        await db.SaveChangesAsync(cancellationToken);
        // The dashboard shows the shop name (top bar without a logo): open dashboards reload their setup.
        await notifier.NotifySetupChangedAsync(shopId, cancellationToken);

        return await GetAsync(cancellationToken);
    }
}
