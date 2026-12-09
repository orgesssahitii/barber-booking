using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Emails;

/// <summary>
/// "Email me about new online bookings": one short email per online booking to every active owner who ticked
/// the box (Staff.NotifyOfOnlineBookings) and has a login email. Queued inside the booking's transaction, like
/// the customer's confirmation. Language: the owner's dashboard language. Bookings staff add themselves (quick
/// add) send nothing: whoever added it already knows.
/// </summary>
public sealed class OwnerNotifications(IApplicationDbContext db, IStaffLogins logins, IEmailOutbox outbox)
{
    public static string Key(int appointmentId, int staffId) => $"appointment:{appointmentId}:owner:{staffId}";

    /// <summary>Returns how many emails were queued. The appointment must be saved (the link needs its Id).</summary>
    public async Task<int> QueueNewOnlineBookingAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        var owners = await db.Staff.AsNoTracking()
            .Where(s => s.ShopId == appointment.ShopId && s.IsActive && s.Role == StaffRole.Owner
                && s.NotifyOfOnlineBookings && s.UserId != null)
            .Select(s => new { s.Id, s.DisplayName, UserId = s.UserId!.Value })
            .ToListAsync(cancellationToken);
        if (owners.Count == 0)
            return 0;

        var accounts = await logins.FindAsync(owners.Select(o => o.UserId).ToList(), cancellationToken);

        var shop = await db.Shops.AsNoTracking().Where(s => s.Id == appointment.ShopId)
            .Select(s => new { s.TimeZone }).SingleAsync(cancellationToken);
        var customer = await db.Customers.AsNoTracking().Where(c => c.Id == appointment.CustomerId)
            .Select(c => new { c.Name, c.Phone, c.Email }).SingleAsync(cancellationToken);
        var service = await db.Services.AsNoTracking().Where(s => s.Id == appointment.ServiceId)
            .Select(s => new { s.Name, s.NameEn }).SingleAsync(cancellationToken);
        var staffName = await db.Staff.AsNoTracking().Where(s => s.Id == appointment.StaffId)
            .Select(s => s.DisplayName).SingleAsync(cancellationToken);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(shop.TimeZone);
        var startLocal = ShopTime.ToLocal(appointment.StartUtc, timeZone);

        var queued = 0;
        foreach (var owner in owners)
        {
            var account = accounts.GetValueOrDefault(owner.UserId);
            if (string.IsNullOrWhiteSpace(account?.Email))
                continue;
            var language = account.Language == Bilingual.English ? Bilingual.English : Bilingual.Albanian;

            var details = new AppointmentEmailDetails(appointment.Id, customer.Name,
                Bilingual.Pick(service.Name, service.NameEn, language), staffName,
                startLocal, ShopTime.ToLocal(appointment.EndUtc, timeZone), appointment.PriceAtBooking, ChangeDeadlineLocal: null);

            var model = new OwnerNewBookingEmail(owner.DisplayName, details, customer.Phone, customer.Email,
                appointment.Notes, DateOnly.FromDateTime(startLocal.DateTime));
            if (await outbox.QueueAsync(new EmailRequest(appointment.ShopId, EmailKind.OwnerNewBooking,
                    Key(appointment.Id, owner.Id), language, account.Email, owner.DisplayName, model)
                {
                    AppointmentId = appointment.Id,
                    StaffId = owner.Id,
                    ExpiresUtc = appointment.StartUtc   // news about a booking that has begun is no news
                }, cancellationToken))
                queued++;
        }
        return queued;
    }
}
