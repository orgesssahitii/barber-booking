using BarberBooking.Application.Common;

namespace BarberBooking.Application.Booking.ManageAppointment;

public sealed class GetAppointmentByTokenHandler(ManagedAppointments appointments, TimeProvider clock)
{
    public async Task<Result<AppointmentDetails>> HandleAsync(string token, CancellationToken cancellationToken = default)
    {
        var found = await appointments.FindAsync(token, cancellationToken);
        if (found is not { } f)
            return ManagedAppointments.NotFound();

        return await appointments.ToDetailsAsync(f.Appointment, f.Shop, clock.GetUtcNow().UtcDateTime, cancellationToken);
    }
}
