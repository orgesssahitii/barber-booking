using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Calendar.GetStaffAppointment;

/// <summary>An appointment as the dashboard shows it. Times are the shop's local wall-clock time.</summary>
public sealed record StaffAppointmentDto(
    int Id,
    int StaffId,
    string StaffName,
    int ServiceId,
    string ServiceName,
    string? ServiceNameEn,
    int CustomerId,
    string CustomerName,
    string CustomerPhone,
    int CustomerNoShowCount,
    DateTimeOffset StartLocal,
    DateTimeOffset EndLocal,
    AppointmentStatus Status,
    BookingSource Source,
    decimal Price,
    string? Notes)
{
    /// <summary>May the current user change it? Filled in by the Web layer (authorization lives there).</summary>
    public bool CanEdit { get; init; }
}

/// <summary>
/// One appointment of the current shop. Note what is missing: no "ShopId == ..." condition. The tenant query
/// filter adds it, so an id from another shop simply is not found (404, nothing revealed).
/// </summary>
public sealed class GetStaffAppointmentHandler(IApplicationDbContext db, ICurrentShop currentShop)
{
    public async Task<Result<StaffAppointmentDto>> HandleAsync(int id, CancellationToken cancellationToken = default)
    {
        var row = await db.Appointments.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new
            {
                a.Id, a.StaffId, StaffName = a.Staff.DisplayName, a.ServiceId, ServiceName = a.Service.Name,
                ServiceNameEn = a.Service.NameEn, a.CustomerId, CustomerName = a.Customer.Name,
                CustomerPhone = a.Customer.Phone, a.Customer.NoShowCount, a.StartUtc, a.EndUtc, a.Status, a.Source,
                a.PriceAtBooking, a.Notes
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
            return Error.NotFound("appointment.not_found", "Appointment not found.");

        var shopId = currentShop.RequiredShopId();
        var timeZoneId = await db.Shops.Where(s => s.Id == shopId).Select(s => s.TimeZone).SingleAsync(cancellationToken);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

        return new StaffAppointmentDto(
            row.Id, row.StaffId, row.StaffName, row.ServiceId, row.ServiceName, row.ServiceNameEn, row.CustomerId,
            row.CustomerName, row.CustomerPhone, row.NoShowCount,
            ShopTime.ToLocal(row.StartUtc, timeZone), ShopTime.ToLocal(row.EndUtc, timeZone),
            row.Status, row.Source, row.PriceAtBooking, row.Notes);
    }
}
