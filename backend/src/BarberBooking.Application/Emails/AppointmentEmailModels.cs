using BarberBooking.Application.Common.Emails;

namespace BarberBooking.Application.Emails;

/// <summary>
/// The appointment as a customer email shows it, already in the email's language (service name picked)
/// and in shop time. ChangeDeadlineLocal: until when the customer can still change or cancel online
/// (null = no longer possible).
/// </summary>
public sealed record AppointmentEmailDetails(
    int AppointmentId,
    string CustomerName,
    string ServiceName,
    string StaffName,
    DateTimeOffset StartLocal,
    DateTimeOffset EndLocal,
    decimal Price,
    DateTimeOffset? ChangeDeadlineLocal);

public sealed record BookingConfirmationEmail(AppointmentEmailDetails Appointment) : IEmailModel;

/// <summary>New time and/or staff member. ByShop: staff changed it (the customer did not ask online).</summary>
public sealed record AppointmentChangedEmail(AppointmentEmailDetails Appointment, bool ByShop) : IEmailModel;

public sealed record AppointmentCancelledEmail(AppointmentEmailDetails Appointment, bool ByShop) : IEmailModel;

public sealed record AppointmentReminderEmail(AppointmentEmailDetails Appointment) : IEmailModel;

/// <summary>
/// To an owner who asked for it: a new online booking. LocalDate + AppointmentId build the dashboard link
/// (the dashboard needs a login: no secret in this email).
/// </summary>
public sealed record OwnerNewBookingEmail(
    string OwnerName,
    AppointmentEmailDetails Appointment,
    string? CustomerPhone,
    string? CustomerEmail,
    string? Notes,
    DateOnly LocalDate) : IEmailModel;
