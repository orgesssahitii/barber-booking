using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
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
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return ManagedAppointments.ChangedConcurrently();
            }
        }

        return await appointments.ToDetailsAsync(appointment, shop, nowUtc, cancellationToken);
    }
}
