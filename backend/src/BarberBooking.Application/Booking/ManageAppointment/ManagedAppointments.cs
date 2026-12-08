using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Booking.ManageAppointment;

/// <summary>Shared lookups and rules for the customer's manage link (view, cancel, reschedule).</summary>
public sealed class ManagedAppointments(IApplicationDbContext db, BookingSchedule schedule, ICurrentShop currentShop)
{
    /// <summary>The appointment for a manage token, tracked (so changes can be saved), plus its shop.</summary>
    public async Task<(Appointment Appointment, ShopInfo Shop)?> FindAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64)
            return null;

        // The link carries no shop, so the token itself says which shop the request works in. One of the few
        // tenant-filter bypasses: it reads only the ShopId of the row whose secret token was presented.
        var shopId = await db.Appointments.AsNoTracking()
            .IgnoreQueryFilters([TenantFilter.Name])
            .Where(a => a.ManageToken == token)
            .Select(a => (int?)a.ShopId)
            .SingleOrDefaultAsync(cancellationToken);
        if (shopId is null)
            return null;
        currentShop.Use(shopId.Value);

        var appointment = await db.Appointments.SingleOrDefaultAsync(a => a.ManageToken == token, cancellationToken);
        if (appointment is null)
            return null;

        var shop = await schedule.FindShopAsync(appointment.ShopId, cancellationToken);
        return shop is null ? null : (appointment, shop);
    }

    /// <summary>Online changes need a Booked appointment and must happen before the shop's cutoff.</summary>
    public static Error? CheckCanChange(Appointment appointment, ShopInfo shop, DateTime nowUtc, string tooLateCode)
    {
        if (appointment.Status != AppointmentStatus.Booked)
            return Error.Conflict("booking.not_active", $"This booking is {appointment.Status.ToString().ToLowerInvariant()} and can no longer be changed.");

        var deadlineUtc = BookingSchedule.ChangeDeadlineUtc(appointment.StartUtc, shop);
        if (nowUtc > deadlineUtc)
        {
            return Error.Conflict(tooLateCode,
                $"Online changes are possible until {shop.CancellationCutoffHours} hours before the appointment. Please call the shop.",
                new Dictionary<string, object?> { ["deadlineLocal"] = ShopTime.ToLocal(deadlineUtc, shop.TimeZone) });
        }

        return null;
    }

    public async Task<AppointmentDetails> ToDetailsAsync(
        Appointment appointment, ShopInfo shop, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var names = await db.Appointments.AsNoTracking()
            .Where(a => a.Id == appointment.Id)
            .Select(a => new { ServiceName = a.Service.Name, ServiceNameEn = a.Service.NameEn, StaffName = a.Staff.DisplayName, CustomerName = a.Customer.Name })
            .SingleAsync(cancellationToken);

        var deadlineUtc = BookingSchedule.ChangeDeadlineUtc(appointment.StartUtc, shop);

        return new AppointmentDetails(
            appointment.Id,
            appointment.Status,
            shop.Slug,
            shop.Name,
            appointment.ServiceId,
            names.ServiceName,
            names.ServiceNameEn,
            appointment.StaffId,
            names.StaffName,
            ShopTime.ToLocal(appointment.StartUtc, shop.TimeZone),
            ShopTime.ToLocal(appointment.EndUtc, shop.TimeZone),
            appointment.PriceAtBooking,
            appointment.Notes,
            names.CustomerName,
            CanChange: appointment.Status == AppointmentStatus.Booked && nowUtc <= deadlineUtc,
            ChangeDeadlineLocal: ShopTime.ToLocal(deadlineUtc, shop.TimeZone));
    }

    public static Error NotFound() =>
        Error.NotFound("booking.not_found", "No booking was found for this link.");

    public static Error ChangedConcurrently() =>
        Error.Conflict("booking.changed_concurrently", "This booking was just changed by someone else. Please reload it.");
}
