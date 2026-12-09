using BarberBooking.Application.Common;
using BarberBooking.Application.Settings.GetShopSettings;
using BarberBooking.Application.Settings.Team;
using BarberBooking.Domain.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.UpdateShopSettings;

/// <summary>
/// The booking rules an owner can change. OpeningHours: the whole week (a missing day = closed);
/// null = leave the hours as they are. ReminderHours: hours before the appointment (0 = off); null = unchanged.
/// NotifyMeOfOnlineBookings: the logged-in owner's own "email me about new online bookings"; null = unchanged.
/// </summary>
public sealed record UpdateShopSettingsCommand(
    int SlotIntervalMinutes,
    int CancellationCutoffHours,
    IReadOnlyList<OpeningHoursDto>? OpeningHours = null,
    int? ReminderHours = null,
    bool? NotifyMeOfOnlineBookings = null);

public sealed class UpdateShopSettingsCommandValidator : AbstractValidator<UpdateShopSettingsCommand>
{
    /// <summary>Divisors of 60, so every hour starts on the grid.</summary>
    public static readonly int[] AllowedSlotIntervals = [5, 10, 15, 20, 30, 60];

    public const int MaxCancellationCutoffHours = 72;
    public const int MaxReminderHours = 72;

    public UpdateShopSettingsCommandValidator()
    {
        RuleFor(c => c.SlotIntervalMinutes)
            .Must(minutes => AllowedSlotIntervals.Contains(minutes))
            .WithMessage($"Use one of {string.Join(", ", AllowedSlotIntervals)} minutes.")
            .OverridePropertyName("slotIntervalMinutes");
        RuleFor(c => c.CancellationCutoffHours)
            .InclusiveBetween(0, MaxCancellationCutoffHours)
            .OverridePropertyName("cancellationCutoffHours");
        RuleFor(c => c.ReminderHours)
            .InclusiveBetween(0, MaxReminderHours)
            .When(c => c.ReminderHours is not null)
            .OverridePropertyName("reminderHours");

        When(c => c.OpeningHours is not null, () =>
        {
            RuleForEach(c => c.OpeningHours).ChildRules(day =>
            {
                day.RuleFor(d => d.DayOfWeek).IsInEnum();
                day.RuleFor(d => d.CloseTime).GreaterThan(d => d.OpenTime).WithMessage("Closing time must be after opening time.");
                day.RuleFor(d => d).Must(d => SaveStaffCommandValidator.OnFiveMinuteGrid(d.OpenTime)
                                              && SaveStaffCommandValidator.OnFiveMinuteGrid(d.CloseTime))
                    .WithMessage("Use times in steps of 5 minutes.");
            }).OverridePropertyName("openingHours");

            // One opening range per day; breaks belong to the staff shifts.
            RuleFor(c => c.OpeningHours!)
                .Must(days => days.Select(d => d.DayOfWeek).Distinct().Count() == days.Count)
                .WithMessage("One opening time per day.")
                .OverridePropertyName("openingHours");
        });
    }
}

/// <summary>
/// Changes the current shop's booking rules and opening hours. Audited like every other settings change.
/// Existing bookings stay where they are, even if they now fall outside the opening hours: the calendar still
/// shows them, the owner decides what to do.
/// </summary>
public sealed class UpdateShopSettingsHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    ICurrentUser currentUser,
    IValidator<UpdateShopSettingsCommand> validator,
    GetShopSettingsHandler settings,
    ICalendarNotifier notifier)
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
        if (command.ReminderHours is { } reminderHours)
            shop.ReminderHours = reminderHours;

        if (command.NotifyMeOfOnlineBookings is { } notify)
        {
            var me = await GetShopSettingsHandler.CurrentStaffQuery(db, currentUser).FirstOrDefaultAsync(cancellationToken);
            if (me is not null)
                me.NotifyOfOnlineBookings = notify;
        }

        if (command.OpeningHours is { } week)
        {
            // Change rows in place where a day stays open, so the audit trail shows "Tuesday 09:00 -> 10:00".
            var rows = await db.OpeningHours.ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                var day = week.FirstOrDefault(d => d.DayOfWeek == row.DayOfWeek);
                if (day is null)
                    db.OpeningHours.Remove(row);
                else
                {
                    row.OpenTime = day.OpenTime;
                    row.CloseTime = day.CloseTime;
                }
            }
            foreach (var day in week.Where(d => rows.All(r => r.DayOfWeek != d.DayOfWeek)))
                db.OpeningHours.Add(new OpeningHours { ShopId = shopId, DayOfWeek = day.DayOfWeek, OpenTime = day.OpenTime, CloseTime = day.CloseTime });
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifySetupChangedAsync(shopId, cancellationToken);

        return await settings.HandleAsync(cancellationToken);
    }
}
