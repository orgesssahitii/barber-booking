using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Calendar.Common;

/// <summary>An appointment as the dashboard shows it. Times are the shop's local wall-clock time.</summary>
public sealed record StaffAppointmentDto(
    int Id,
    int StaffId,
    string StaffName,
    int ServiceId,
    string ServiceName,
    string? ServiceNameEn,
    int DepartmentId,
    int CustomerId,
    string CustomerName,
    string? CustomerPhone,   // null: a walk-in added without a phone
    int CustomerNoShowCount,
    DateTimeOffset StartLocal,
    DateTimeOffset EndLocal,
    AppointmentStatus Status,
    BookingSource Source,
    decimal Price,
    string? Notes,
    byte[] RowVersion)   // JSON: Base64 text; sent back on PATCH (optimistic concurrency)
{
    /// <summary>May the current user change it? Filled in by the Web layer (authorization lives there).</summary>
    public bool CanEdit { get; init; }
}

/// <summary>
/// Loads appointments for the dashboard. No "ShopId == ..." anywhere: the tenant query filter adds it, so an
/// id from another shop simply is not found.
/// </summary>
public sealed class StaffAppointments(IApplicationDbContext db, ICurrentShop currentShop)
{
    public async Task<List<StaffAppointmentDto>> LoadAsync(IQueryable<Appointment> query, CancellationToken cancellationToken)
    {
        var rows = await query.AsNoTracking()
            .Select(a => new
            {
                a.Id, a.StaffId, StaffName = a.Staff.DisplayName, a.ServiceId, ServiceName = a.Service.Name,
                ServiceNameEn = a.Service.NameEn, a.Service.DepartmentId, a.CustomerId, CustomerName = a.Customer.Name,
                CustomerPhone = a.Customer.Phone, a.Customer.NoShowCount, a.StartUtc, a.EndUtc, a.Status, a.Source,
                a.PriceAtBooking, a.Notes, a.RowVersion
            })
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
            return [];

        var timeZone = await ShopTimeZoneAsync(cancellationToken);
        return rows.Select(r => new StaffAppointmentDto(
                r.Id, r.StaffId, r.StaffName, r.ServiceId, r.ServiceName, r.ServiceNameEn, r.DepartmentId, r.CustomerId,
                r.CustomerName, r.CustomerPhone, r.NoShowCount,
                ShopTime.ToLocal(r.StartUtc, timeZone), ShopTime.ToLocal(r.EndUtc, timeZone),
                r.Status, r.Source, r.PriceAtBooking, r.Notes, r.RowVersion))
            .ToList();
    }

    public async Task<StaffAppointmentDto?> LoadOneAsync(int id, CancellationToken cancellationToken) =>
        (await LoadAsync(db.Appointments.Where(a => a.Id == id), cancellationToken)).SingleOrDefault();

    public async Task<TimeZoneInfo> ShopTimeZoneAsync(CancellationToken cancellationToken)
    {
        var shopId = currentShop.RequiredShopId();
        var id = await db.Shops.Where(s => s.Id == shopId).Select(s => s.TimeZone).SingleAsync(cancellationToken);
        return TimeZoneInfo.FindSystemTimeZoneById(id);
    }

    public static Error NotFound() => Error.NotFound("appointment.not_found", "Appointment not found.");
}
