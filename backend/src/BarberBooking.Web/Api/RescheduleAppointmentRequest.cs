namespace BarberBooking.Web.Api;

/// <summary>Body of POST /api/public/appointments/{token}/reschedule. staffId null = anyone available.</summary>
public sealed record RescheduleAppointmentRequest(string? StartLocal, int? StaffId);
