namespace BarberBooking.Web.Api;

/// <summary>
/// Body of POST /api/public/{slug}/appointments.
/// startLocal: the shop's local time, "2027-06-08T10:00" or as returned by the slots endpoint
/// ("2027-06-08T10:00:00+02:00"). staffId null = anyone available.
/// language: "sq" or "en", the page's language (default "sq"); the customer's emails are written in it.
/// website: honeypot. The booking form renders it hidden and leaves it empty; a value means a bot.
/// </summary>
public sealed record CreateAppointmentRequest(
    int? ServiceId,
    int? StaffId,
    string? StartLocal,
    string? CustomerName,
    string? CustomerPhone,
    string? CustomerEmail,
    string? Notes,
    string? Language = null,
    string? Website = null);
