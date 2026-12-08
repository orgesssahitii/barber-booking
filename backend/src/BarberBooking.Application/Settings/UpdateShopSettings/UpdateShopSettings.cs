using BarberBooking.Application.Common;
using BarberBooking.Application.Settings.GetShopSettings;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.UpdateShopSettings;

/// <summary>The booking rules an owner can change (the full settings screen comes later).</summary>
public sealed record UpdateShopSettingsCommand(int SlotIntervalMinutes, int CancellationCutoffHours);

public sealed class UpdateShopSettingsCommandValidator : AbstractValidator<UpdateShopSettingsCommand>
{
    /// <summary>Divisors of 60, so every hour starts on the grid.</summary>
    public static readonly int[] AllowedSlotIntervals = [5, 10, 15, 20, 30, 60];

    public UpdateShopSettingsCommandValidator()
    {
        RuleFor(c => c.SlotIntervalMinutes)
            .Must(minutes => AllowedSlotIntervals.Contains(minutes))
            .WithMessage($"Use one of {string.Join(", ", AllowedSlotIntervals)} minutes.")
            .OverridePropertyName("slotIntervalMinutes");
        RuleFor(c => c.CancellationCutoffHours)
            .InclusiveBetween(0, 72)
            .OverridePropertyName("cancellationCutoffHours");
    }
}

/// <summary>Changes the current shop's booking rules. Audited like every other settings change.</summary>
public sealed class UpdateShopSettingsHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    IValidator<UpdateShopSettingsCommand> validator,
    GetShopSettingsHandler settings)
{
    public async Task<Result<ShopSettingsDto>> HandleAsync(UpdateShopSettingsCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("settings.invalid");

        // Shops are not tenant-filtered: always the user's own shop, never an id from the request.
        var shopId = currentShop.RequiredShopId();
        var shop = await db.Shops.SingleOrDefaultAsync(s => s.Id == shopId, cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", "Shop not found.");

        shop.SlotIntervalMinutes = command.SlotIntervalMinutes;
        shop.CancellationCutoffHours = command.CancellationCutoffHours;
        await db.SaveChangesAsync(cancellationToken);

        return await settings.HandleAsync(cancellationToken);
    }
}
