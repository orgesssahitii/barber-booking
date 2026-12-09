using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Customers;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Calendar.QuickAdd;

/// <summary>A booking taken by staff (phone call, Instagram message, someone walking in).</summary>
public sealed record QuickAddAppointmentCommand(
    string? CustomerPhone,
    string? CustomerName,
    int ServiceId,
    int StaffId,
    DateTime StartLocal,
    BookingSource Source,
    string? Notes,
    bool OverrideWarnings);

public sealed class QuickAddAppointmentCommandValidator : AbstractValidator<QuickAddAppointmentCommand>
{
    public QuickAddAppointmentCommandValidator()
    {
        // A phone is required, except for someone walking in who doesn't want to give one. Then the name is.
        RuleFor(c => c.CustomerPhone)
            .Must(phone => PhoneNumbers.TryNormalize(phone, out _))
            .WithMessage("Enter a valid phone number.")
            .Unless(c => c.Source == BookingSource.WalkIn && string.IsNullOrWhiteSpace(c.CustomerPhone))
            .OverridePropertyName("customerPhone");
        RuleFor(c => c.CustomerName)
            .NotEmpty()
            .WithMessage("Enter the customer's name.")
            .When(c => string.IsNullOrWhiteSpace(c.CustomerPhone))
            .OverridePropertyName("customerName");
        RuleFor(c => c.CustomerName).MaximumLength(150).OverridePropertyName("customerName");
        RuleFor(c => c.ServiceId).GreaterThan(0).OverridePropertyName("serviceId");
        RuleFor(c => c.StaffId).GreaterThan(0).OverridePropertyName("staffId");
        RuleFor(c => c.StartLocal)
            .Must(start => start.Second == 0 && start.Millisecond == 0)
            .WithMessage("Use whole minutes.")
            .OverridePropertyName("startLocal");
        RuleFor(c => c.Source)
            .Must(source => source is BookingSource.Phone or BookingSource.Instagram or BookingSource.WalkIn)
            .WithMessage("Use Phone, Instagram or WalkIn (Online is for customers' own bookings).")
            .OverridePropertyName("source");
        RuleFor(c => c.Notes).MaximumLength(500).OverridePropertyName("notes");
    }
}

/// <summary>
/// Staff add a booking. Same locks and slot rules as online booking (so the two can never double-book each
/// other), plus the two-step override: a start that only breaks soft rules gets 409 needs_confirmation, and
/// the same request with OverrideWarnings = true books it.
/// </summary>
public sealed class QuickAddAppointmentHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    BookingSchedule schedule,
    StaffBookingRules rules,
    StaffAppointments appointments,
    IScheduleLock scheduleLock,
    ICalendarNotifier notifier,
    IValidator<QuickAddAppointmentCommand> validator,
    TimeProvider clock)
{
    public async Task<Result<StaffAppointmentDto>> HandleAsync(QuickAddAppointmentCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("booking.invalid_request");

        var shop = await schedule.FindShopAsync(currentShop.RequiredShopId(), cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", "Shop not found.");

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var timeCheck = StaffBookingRules.CheckStartTime(command.StartLocal, shop, nowUtc, "startLocal", out var startUtc);
        if (timeCheck is not null)
            return timeCheck;
        var localDate = DateOnly.FromDateTime(command.StartLocal);

        var service = await schedule.FindServiceAsync(shop.Id, command.ServiceId, cancellationToken);
        if (service is null)
            return Error.NotFound("service.not_found", $"Service {command.ServiceId} was not found.");
        var staff = await rules.FindStaffForServiceAsync(command.StaffId, service.Id, cancellationToken);
        if (staff is null)
        {
            // A choice in the form, not a missing page: 400 on the field so the drawer can show it there.
            return Error.Validation("booking.invalid_request", "This staff member does not offer this service.",
                new Dictionary<string, string[]> { ["staffId"] = ["This staff member does not offer this service."] });
        }

        // Valid or (walk-in only) empty: checked by the validator. Null = no phone.
        string? phone = PhoneNumbers.TryNormalize(command.CustomerPhone, out var normalized) ? normalized : null;

        // --- Critical section: same lock names as online booking ---
        await using var scope = await scheduleLock.AcquireAsync(
            ScheduleLockKeys.ForBooking([staff.Id], localDate, shop.Id, phone), cancellationToken);
        if (scope is null)
            return Error.Conflict("booking.busy", "The schedule is busy right now. Please try again.");

        var (placement, schedules) = await rules.CheckAsync(shop, service, staff.Id, command.StartLocal, startUtc, nowUtc, null, cancellationToken);
        if (placement.Conflicts.Count > 0)
            return StaffBookingRules.SlotTaken(placement, shop, service, staff, localDate, schedules);
        if (placement.Warnings.Count > 0 && !command.OverrideWarnings)
            return StaffBookingRules.NeedsConfirmation(placement);

        // Without a phone there is no way to tell who it is: always a new customer, never merged with anyone.
        var customer = phone is null ? null : await db.Customers.SingleOrDefaultAsync(c => c.Phone == phone, cancellationToken);
        if (customer is null)
        {
            if (string.IsNullOrWhiteSpace(command.CustomerName))
            {
                return Error.Validation("booking.invalid_request", "A new customer needs a name.",
                    new Dictionary<string, string[]> { ["customerName"] = ["Enter the customer's name."] });
            }
            customer = new Customer { ShopId = shop.Id, Name = command.CustomerName.Trim(), Phone = phone };
            db.Customers.Add(customer);
        }
        // An existing customer keeps the name the shop knows them by.

        var appointment = new Appointment
        {
            ShopId = shop.Id,
            StaffId = staff.Id,
            Customer = customer,
            ServiceId = service.Id,
            StartUtc = startUtc,
            EndUtc = startUtc.AddMinutes(service.DurationMinutes),
            Status = AppointmentStatus.Booked,
            Source = command.Source,
            PriceAtBooking = service.Price,
            Notes = string.IsNullOrWhiteSpace(command.Notes) ? null : command.Notes.Trim(),
            ManageToken = ManageTokens.Create(),
            CreatedUtc = nowUtc
        };
        db.Appointments.Add(appointment);

        await db.SaveChangesAsync(cancellationToken);
        await scope.CommitAsync(cancellationToken);

        await notifier.NotifyAsync(new CalendarChange(shop.Id, CalendarChangeKinds.AppointmentCreated,
            [staff.Id], [localDate], appointment.Id, appointment.Source), cancellationToken);

        return (await appointments.LoadOneAsync(appointment.Id, cancellationToken))!;
    }
}
