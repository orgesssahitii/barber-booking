using BarberBooking.Domain.Enums;

namespace BarberBooking.Application.Booking.ManageAppointment;

/// <summary>
/// The booking as its customer sees it through the manage link. CanChange tells the client whether
/// cancel/reschedule are still allowed; ChangeDeadlineLocal is the last moment for that.
/// </summary>
public sealed record AppointmentDetails(
    int AppointmentId,
    AppointmentStatus Status,
    string ShopSlug,
    string ShopName,
    int ServiceId,
    string ServiceName,
    string? ServiceNameEn,
    int StaffId,
    string StaffName,
    DateTimeOffset StartLocal,
    DateTimeOffset EndLocal,
    decimal Price,
    string? Notes,
    string CustomerName,
    bool CanChange,
    DateTimeOffset ChangeDeadlineLocal);
