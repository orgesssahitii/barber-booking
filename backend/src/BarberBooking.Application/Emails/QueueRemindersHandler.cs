using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BarberBooking.Application.Emails;

/// <summary>
/// One reminder scan for one shop (the background job runs it every few minutes, one scope per shop).
/// A reminder is due for a Booked appointment with an email address once "now" is within the shop's
/// ReminderHours (default 24) before its start. Exactly once: the outbox key contains the appointment
/// and its start, so later scans find it already queued; a moved appointment gets one for its new time.
/// Skipped when there is nothing to remind of: booked (or moved) less than ReminderHours before the
/// start (the confirmation just told them), cancelled, or ReminderHours = 0 (off).
/// </summary>
public sealed class QueueRemindersHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    AppointmentEmails emails,
    TimeProvider clock,
    ILogger<QueueRemindersHandler> logger)
{
    /// <summary>Shops that send reminders. Shop is the tenant directory, readable without a current shop.</summary>
    public static Task<List<int>> ShopsWithRemindersAsync(IApplicationDbContext db, CancellationToken cancellationToken) =>
        db.Shops.AsNoTracking().Where(s => s.ReminderHours > 0).Select(s => s.Id).ToListAsync(cancellationToken);

    /// <summary>Queues the shop's due reminders. Returns how many were queued.</summary>
    public async Task<int> HandleAsync(int shopId, CancellationToken cancellationToken = default)
    {
        currentShop.Use(shopId);

        var hours = await db.Shops.Where(s => s.Id == shopId).Select(s => s.ReminderHours).SingleAsync(cancellationToken);
        if (hours <= 0)
            return 0;

        var now = clock.GetUtcNow().UtcDateTime;
        var until = now.AddHours(hours);

        // Uses the (StaffId, StartUtc) index poorly but the window is small: at most a few days of one shop.
        var due = await db.Appointments.AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.Booked
                && a.StartUtc > now && a.StartUtc <= until
                && a.CreatedUtc <= a.StartUtc.AddHours(-hours)
                && a.Customer.Email != null)
            .OrderBy(a => a.StartUtc)
            .ToListAsync(cancellationToken);

        var queued = 0;
        foreach (var appointment in due)
        {
            // Moved into the window: the change email (sent or still waiting) already has the details.
            var windowStart = appointment.StartUtc.AddHours(-hours);
            var recentlyTold = await db.EmailMessages.AnyAsync(m => m.AppointmentId == appointment.Id
                && (m.Kind == EmailKind.BookingConfirmation || m.Kind == EmailKind.RescheduleConfirmation)
                && m.CreatedUtc >= windowStart && m.GaveUpUtc == null, cancellationToken);
            if (recentlyTold)
                continue;

            if (await emails.QueueReminderAsync(appointment, cancellationToken))
                queued++;
        }

        if (queued == 0)
            return 0;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            // Another app instance queued the same reminder a moment earlier (unique key). Nothing is lost:
            // the next scan skips what exists and queues anything still missing.
            logger.LogInformation(exception, "Reminder scan for shop {ShopId} raced another instance; retrying next round", shopId);
            return 0;
        }

        return queued;
    }
}
