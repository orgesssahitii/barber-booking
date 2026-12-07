namespace BarberBooking.Application.Booking.GetAvailableSlots;

/// <summary>
/// "Which start times are free for this service on this day?"
/// StaffId null means "anyone available": every active staff member who offers the service.
/// </summary>
public sealed record GetAvailableSlotsQuery(string ShopSlug, int ServiceId, int? StaffId, DateOnly LocalDate);
