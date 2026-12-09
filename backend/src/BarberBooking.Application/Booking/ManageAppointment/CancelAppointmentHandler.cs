using BarberBooking.Application.Common;
using BarberBooking.Application.Emails;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Booking.ManageAppointment;

/// <summary>
/// Customer cancels through the manage link. Allowed while Booked and up to the shop's cutoff before the
/// start. Cancelling only frees time, so no schedule lock is needed; the RowVersion check catches a
/// cancel and a reschedule of the same booking racing each other. Cancelling twice is not an error.
/// </summary>
public sealed class CancelAppointmentHandler(
    IApplicationDbContext db,
    ManagedAppointments appointments,
    ICalendarNotifier notifier,
    AppointmentEmails emails,
    TimeProvider clock)
{
    public async Task<Result<AppointmentDetails>> HandleAsync(string token, CancellationToken cancellationToken = default)
    {
        var found = await appointments.FindAsync(token, cancellationToken);
        if (found is not var (appointment, shop))
            return ManagedAppointments.NotFound();

        var nowUtc = clock.GetUtcNow().UtcDateTime;

        if (appointment.Status != AppointmentStatus.Cancelled)
        {
            var notAllowed = ManagedAppointments.CheckCanChange(appointment, shop, nowUtc, "booking.cancel_too_late");
            if (notAllowed is not null)
                return notAllowed;

            appointment.Status = AppointmentStatus.Cancelled;
            await emails.QueueCancelledAsync(appointment, ChangedBy.Customer, cancellationToken);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return ManagedAppointments.ChangedConcurrently();
            }

            await notifier.NotifyAsync(new CalendarChange(shop.Id, CalendarChangeKinds.AppointmentUpdated,
                [appointment.StaffId], [ShopTime.LocalDate(appointment.StartUtc, shop.TimeZone)], appointment.Id, appointment.Source),
                cancellationToken);
        }

        return await appointments.ToDetailsAsync(appointment, shop, nowUtc, cancellationToken);
    }
}
