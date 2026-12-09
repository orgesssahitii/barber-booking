using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Booking.GetAvailableSlots;
using BarberBooking.Application.Common;
using BarberBooking.Application.Emails;
using BarberBooking.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Booking.ManageAppointment;

/// <summary>
/// Same protection as a new booking: lock "staff:{id}:{date}" for every candidate on the new day, re-run
/// the SlotCalculator (ignoring this appointment, so it can move into time overlapping its old slot),
/// update, commit. The RowVersion check catches a parallel cancel/reschedule of the same booking.
/// The manage token and the price stay the same.
/// </summary>
public sealed class RescheduleAppointmentHandler(
    IApplicationDbContext db,
    ManagedAppointments appointments,
    BookingSchedule schedule,
    IScheduleLock scheduleLock,
    IValidator<RescheduleAppointmentCommand> validator,
    ICalendarNotifier notifier,
    AppointmentEmails emails,
    TimeProvider clock)
{
    public async Task<Result<AppointmentDetails>> HandleAsync(
        RescheduleAppointmentCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("booking.invalid_request");

        var found = await appointments.FindAsync(command.Token, cancellationToken);
        if (found is not var (appointment, shop))
            return ManagedAppointments.NotFound();

        var nowUtc = clock.GetUtcNow().UtcDateTime;

        var notAllowed = ManagedAppointments.CheckCanChange(appointment, shop, nowUtc, "booking.change_too_late");
        if (notAllowed is not null)
            return notAllowed;

        var timeCheck = BookingSchedule.CheckStartTime(
            command.StartLocal, command.StartOffset, shop, nowUtc, nameof(command.StartLocal), out var startUtc);
        if (timeCheck is not null)
            return timeCheck;
        var localDate = DateOnly.FromDateTime(command.StartLocal);

        var service = await schedule.FindServiceAsync(shop.Id, appointment.ServiceId, cancellationToken);
        if (service is null)
            return Error.Conflict("booking.service_unavailable", "This service is no longer offered online. Please call the shop.");

        var candidates = await schedule.FindStaffForServiceAsync(shop.Id, service.Id, command.StaffId, cancellationToken);
        if (candidates.Count == 0)
        {
            return command.StaffId is null
                ? Error.Conflict("booking.no_staff", "Nobody offers this service at the moment.")
                : Error.NotFound("staff.not_found", $"Staff member {command.StaffId} was not found or does not offer this service.");
        }

        await using var scope = await scheduleLock.AcquireAsync(
            ScheduleLockKeys.ForStaffDays(candidates.Select(c => c.Id), localDate), cancellationToken);
        if (scope is null)
            return Error.Conflict("booking.busy", "The schedule is busy right now. Please try again.");

        var schedules = await schedule.ComputeAsync(
            shop, service, candidates.Select(c => c.Id).ToList(), localDate, nowUtc, appointment.Id, cancellationToken);

        // Keep the current staff member when they are free; otherwise the one with the fewest appointments.
        var chosen = candidates
            .Where(c => schedules[c.Id].Slots.Any(s => s.StartUtc == startUtc))
            .OrderBy(c => c.Id == appointment.StaffId ? 0 : 1)
            .ThenBy(c => schedules[c.Id].AppointmentCount)
            .ThenBy(c => c.Id)
            .FirstOrDefault();

        if (chosen is null)
        {
            return Error.Conflict(
                "booking.slot_taken",
                "This time is not available. Please choose another one.",
                new Dictionary<string, object?>
                {
                    ["availableSlots"] = GetAvailableSlotsHandler.BuildResult(shop, service, localDate, candidates, schedules)
                });
        }

        var before = (appointment.StaffId, appointment.StartUtc, Date: ShopTime.LocalDate(appointment.StartUtc, shop.TimeZone));
        appointment.StaffId = chosen.Id;
        appointment.StartUtc = startUtc;
        appointment.EndUtc = startUtc.AddMinutes(service.DurationMinutes);
        if (appointment.StartUtc != before.StartUtc || appointment.StaffId != before.StaffId)
            await emails.QueueChangedAsync(appointment, ChangedBy.Customer, cancellationToken);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ManagedAppointments.ChangedConcurrently();
        }

        await scope.CommitAsync(cancellationToken);

        await notifier.NotifyAsync(new CalendarChange(shop.Id, CalendarChangeKinds.AppointmentUpdated,
            [.. new[] { before.StaffId, chosen.Id }.Distinct()], [.. new[] { before.Date, localDate }.Distinct()],
            appointment.Id, appointment.Source), cancellationToken);

        return await appointments.ToDetailsAsync(appointment, shop, nowUtc, cancellationToken);
    }
}
