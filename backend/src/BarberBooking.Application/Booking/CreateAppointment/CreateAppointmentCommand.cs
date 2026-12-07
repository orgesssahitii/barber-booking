namespace BarberBooking.Application.Booking.CreateAppointment;

/// <summary>
/// An online booking. StartLocal is the shop's local wall-clock time. StartOffset is optional: if the client
/// sends one (e.g. echoing "09:00+02:00" from the slots list) it must match the shop's offset at that time.
/// StaffId null = anyone available.
/// </summary>
public sealed record CreateAppointmentCommand(
    string ShopSlug,
    int ServiceId,
    int? StaffId,
    DateTime StartLocal,
    TimeSpan? StartOffset,
    string CustomerName,
    string CustomerPhone,
    string? CustomerEmail,
    string? Notes);
