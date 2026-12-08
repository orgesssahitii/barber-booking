namespace BarberBooking.Application.Booking.GetAvailableSlots;

/// <summary>
/// "Which start times are free for this service on this day?"
/// StaffId null means "anyone available": every active staff member who offers the service.
/// ManageToken (optional): the booking the customer is moving. Its own time then counts as free, so the
/// list matches what reschedule accepts (it ignores the appointment being moved too).
/// </summary>
public sealed record GetAvailableSlotsQuery(
    string ShopSlug, int ServiceId, int? StaffId, DateOnly LocalDate, string? ManageToken = null);
