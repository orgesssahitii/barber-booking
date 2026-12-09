using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Common;
using BarberBooking.Application.Emails;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Calendar.UpdateAppointment;

/// <summary>
/// Either a status change (Status) or a move (StartLocal and/or StaffId), never both in one request.
/// RowVersion = the version the client last saw; if the appointment changed since, the answer is 409.
/// </summary>
public sealed record UpdateStaffAppointmentCommand(
    int Id,
    byte[]? RowVersion,
    AppointmentStatus? Status,
    int? StaffId,
    DateTime? StartLocal,
    bool OverrideWarnings);

public sealed class UpdateStaffAppointmentCommandValidator : AbstractValidator<UpdateStaffAppointmentCommand>
{
    public UpdateStaffAppointmentCommandValidator()
    {
        RuleFor(c => c.RowVersion).NotEmpty().OverridePropertyName("rowVersion");
        RuleFor(c => c)
            .Must(c => (c.Status is not null) != (c.StaffId is not null || c.StartLocal is not null))
            .WithMessage("Send either a status, or a new start time and/or staff member.")
            .OverridePropertyName("status");
        RuleFor(c => c.Status).IsInEnum().OverridePropertyName("status");
        RuleFor(c => c.StartLocal)
            .Must(start => start is null || (start.Value.Second == 0 && start.Value.Millisecond == 0))
            .WithMessage("Use whole minutes.")
            .OverridePropertyName("startLocal");
    }
}

public sealed class UpdateStaffAppointmentHandler(
    IApplicationDbContext db,
    BookingSchedule schedule,
    StaffBookingRules rules,
    StaffAppointments appointments,
    IScheduleLock scheduleLock,
    ICalendarNotifier notifier,
    IValidator<UpdateStaffAppointmentCommand> validator,
    AppointmentEmails emails,
    TimeProvider clock)
{
    public async Task<Result<StaffAppointmentDto>> HandleAsync(UpdateStaffAppointmentCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("appointment.invalid_request");

        var appointment = await db.Appointments.SingleOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        if (appointment is null)
            return StaffAppointments.NotFound();

        // Optimistic concurrency: the client's version must be the current one (checked again by the UPDATE itself).
        if (!appointment.RowVersion.AsSpan().SequenceEqual(command.RowVersion))
            return ChangedConcurrently();
        db.Entry(appointment).Property(a => a.RowVersion).OriginalValue = command.RowVersion!;

        var shop = (await schedule.FindShopAsync(appointment.ShopId, cancellationToken))!;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var before = (appointment.StaffId, Date: ShopTime.LocalDate(appointment.StartUtc, shop.TimeZone));

        var result = command.Status is { } status
            ? await ChangeStatusAsync(appointment, status, nowUtc, cancellationToken)
            : await MoveAsync(appointment, command, shop, nowUtc, cancellationToken);
        if (result is not null)
            return result;

        var after = (appointment.StaffId, Date: ShopTime.LocalDate(appointment.StartUtc, shop.TimeZone));
        await notifier.NotifyAsync(new CalendarChange(shop.Id, CalendarChangeKinds.AppointmentUpdated,
            [.. new[] { before.StaffId, after.StaffId }.Distinct()], [.. new[] { before.Date, after.Date }.Distinct()],
            appointment.Id, appointment.Source), cancellationToken);

        return (await appointments.LoadOneAsync(appointment.Id, cancellationToken))!;
    }

    /// <summary>
    /// Booked -> Completed / NoShow / Cancelled; Completed or NoShow -> Booked (undo a wrong tap). Cancelled is
    /// final (add a new booking instead). Done / no-show only once the appointment has started.
    /// NoShowCount follows the status, so an undo also undoes the count.
    /// </summary>
    private async Task<Error?> ChangeStatusAsync(Appointment appointment, AppointmentStatus status, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var current = appointment.Status;
        if (status == current)
            return null;
        if (current == AppointmentStatus.Cancelled)
            return Error.Conflict("appointment.cancelled", "A cancelled appointment cannot be changed. Add a new booking instead.");
        if (status == AppointmentStatus.Cancelled && current != AppointmentStatus.Booked)
            return Error.Conflict("appointment.not_booked", "Only a booked appointment can be cancelled.");
        if (status is AppointmentStatus.Completed or AppointmentStatus.NoShow && nowUtc < appointment.StartUtc)
            return Error.Conflict("appointment.not_started", "An appointment can be marked done or no-show once it has started.");
        if (status is AppointmentStatus.Completed or AppointmentStatus.NoShow && current is AppointmentStatus.Completed or AppointmentStatus.NoShow)
            return Error.Conflict("appointment.not_booked", "Set it back to booked first.");

        if (current == AppointmentStatus.NoShow || status == AppointmentStatus.NoShow)
        {
            var customer = await db.Customers.SingleAsync(c => c.Id == appointment.CustomerId, cancellationToken);
            customer.NoShowCount = status == AppointmentStatus.NoShow
                ? customer.NoShowCount + 1
                : Math.Max(0, customer.NoShowCount - 1);
        }

        appointment.Status = status;
        if (status == AppointmentStatus.Cancelled)
            await emails.QueueCancelledAsync(appointment, ChangedBy.Shop, cancellationToken);
        return await SaveAsync(cancellationToken);
    }

    /// <summary>A new start and/or staff member, under the target staff day's lock, with the same rules as quick add.</summary>
    private async Task<Error?> MoveAsync(
        Appointment appointment, UpdateStaffAppointmentCommand command, ShopInfo shop, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (appointment.Status != AppointmentStatus.Booked)
            return Error.Conflict("appointment.not_booked", "Only a booked appointment can be moved.");

        var startLocal = command.StartLocal ?? ShopTime.ToLocal(appointment.StartUtc, shop.TimeZone).DateTime;
        var staffId = command.StaffId ?? appointment.StaffId;
        var timeCheck = StaffBookingRules.CheckStartTime(startLocal, shop, nowUtc, "startLocal", out var startUtc);
        if (timeCheck is not null)
            return timeCheck;
        if (startUtc == appointment.StartUtc && staffId == appointment.StaffId)
            return null;

        var service = await rules.FindServiceAsync(appointment.ServiceId, cancellationToken);
        var staff = await rules.FindStaffForServiceAsync(staffId, appointment.ServiceId, cancellationToken);
        if (service is null || staff is null)
        {
            return Error.Validation("appointment.invalid_request", "This staff member does not offer this service.",
                new Dictionary<string, string[]> { ["staffId"] = ["This staff member does not offer this service."] });
        }

        var localDate = DateOnly.FromDateTime(startLocal);
        // Only the target day needs the lock: moving away from a time only frees it.
        await using var scope = await scheduleLock.AcquireAsync(ScheduleLockKeys.ForStaffDays([(staff.Id, localDate)]), cancellationToken);
        if (scope is null)
            return Error.Conflict("booking.busy", "The schedule is busy right now. Please try again.");

        var (placement, schedules) = await rules.CheckAsync(shop, service, staff.Id, startLocal, startUtc, nowUtc, appointment.Id, cancellationToken);
        if (placement.Conflicts.Count > 0)
            return StaffBookingRules.SlotTaken(placement, shop, service, staff, localDate, schedules);
        if (placement.Warnings.Count > 0 && !command.OverrideWarnings)
            return StaffBookingRules.NeedsConfirmation(placement);

        appointment.StaffId = staff.Id;
        appointment.StartUtc = startUtc;
        appointment.EndUtc = startUtc.AddMinutes(service.DurationMinutes);
        await emails.QueueChangedAsync(appointment, ChangedBy.Shop, cancellationToken);

        var error = await SaveAsync(cancellationToken);
        if (error is null)
            await scope.CommitAsync(cancellationToken);
        return error;
    }

    private async Task<Error?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ChangedConcurrently();
        }
    }

    private static Error ChangedConcurrently() =>
        Error.Conflict("appointment.changed_concurrently", "Someone else changed this appointment just now. Reload and try again.");
}
