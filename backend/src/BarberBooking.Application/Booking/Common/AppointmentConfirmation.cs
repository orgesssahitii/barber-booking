namespace BarberBooking.Application.Booking.Common;

/// <summary>What the customer sees after booking. ManageToken goes into their cancel/reschedule link.</summary>
public sealed record AppointmentConfirmation(
    int AppointmentId,
    int ServiceId,
    string ServiceName,
    string? ServiceNameEn,
    int StaffId,
    string StaffName,
    DateTimeOffset StartLocal,
    DateTimeOffset EndLocal,
    decimal Price,
    string ManageToken);
