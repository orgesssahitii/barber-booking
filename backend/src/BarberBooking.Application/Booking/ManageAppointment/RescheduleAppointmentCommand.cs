using FluentValidation;

namespace BarberBooking.Application.Booking.ManageAppointment;

/// <summary>
/// Move a booking to a new start (same service). StaffId: a specific person, or null for anyone available
/// (the current staff member is kept if they are free at the new time).
/// </summary>
public sealed record RescheduleAppointmentCommand(string Token, DateTime StartLocal, TimeSpan? StartOffset, int? StaffId);

public sealed class RescheduleAppointmentCommandValidator : AbstractValidator<RescheduleAppointmentCommand>
{
    public RescheduleAppointmentCommandValidator()
    {
        RuleFor(c => c.StartLocal).NotEqual(default(DateTime)).WithMessage("A start time is required.");
        RuleFor(c => c.StaffId).GreaterThan(0).When(c => c.StaffId is not null);
    }
}
