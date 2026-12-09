using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Emails;

/// <summary>Who made a change: the customer through the manage link, or the shop in the dashboard.</summary>
public enum ChangedBy
{
    Customer,
    Shop
}

/// <summary>
/// Queues the customer's emails about an appointment. Called by the use cases right before their own
/// SaveChanges (after it for a new booking, whose Id is needed), so each email commits or rolls back with
/// the change. Uses the appointment's tracked values (the new time, the new staff member), not the database's.
/// Only for customers with an email address, and never about the past.
///
/// Changes and cancellations:
/// - the customer's own (manage link): sent at once, they are waiting for it;
/// - the shop's (dashboard): sent after a one-minute grace period. Any change email still waiting for the
///   same appointment is replaced by the newer one, so a slip of the hand corrected within the minute
///   (moved to the wrong time and back, moved then cancelled), or a customer acting on their link within
///   that minute, ends in one email describing the final state, not a series.
/// </summary>
public sealed class AppointmentEmails(IApplicationDbContext db, IEmailOutbox outbox, TimeProvider clock)
{
    public static readonly TimeSpan ShopChangeDelay = TimeSpan.FromMinutes(1);

    private static readonly EmailKind[] ChangeKinds = [EmailKind.RescheduleConfirmation, EmailKind.CancellationConfirmation];

    private sealed record EmailData(
        int ShopId, string Language, string ToAddress, string ToName, string ManageToken,
        string ShopName, string? ShopAddress, AppointmentEmailDetails Details);

    public static string ConfirmationKey(int appointmentId) => $"appointment:{appointmentId}:confirmation";
    public static string CancellationKey(int appointmentId) => $"appointment:{appointmentId}:cancelled";
    public static string ReminderKey(int appointmentId, DateTime startUtc) => $"appointment:{appointmentId}:reminder:{startUtc:yyyyMMddHHmm}";

    /// <summary>Booking confirmation with the manage link and an .ics file. The appointment must be saved (it needs its Id).</summary>
    public async Task<bool> QueueConfirmationAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        var now = Now;
        var data = await LoadAsync(appointment, now, cancellationToken);
        if (data is null)
            return false;

        return await outbox.QueueAsync(Request(data, EmailKind.BookingConfirmation, ConfirmationKey(appointment.Id),
            new BookingConfirmationEmail(data.Details)) with
        {
            Secret = data.ManageToken,
            Attachment = Invite(data, appointment, sequence: 0, now)
        }, cancellationToken);
    }

    /// <summary>New time and/or staff member, with an updated .ics file.</summary>
    public async Task<bool> QueueChangedAsync(Appointment appointment, ChangedBy by, CancellationToken cancellationToken)
    {
        var now = Now;
        var data = await LoadAsync(appointment, now, cancellationToken);
        if (data is null)
            return false;

        await SupersedePendingAsync(appointment.Id, now, cancellationToken);

        // Each change is its own event (moving back to an earlier time is a new change, too).
        var key = $"appointment:{appointment.Id}:changed:{now:yyyyMMddHHmmssfff}";
        // A newer SEQUENCE than any earlier file for this appointment: minutes since it was booked.
        var sequence = Math.Max(1, (int)(now - appointment.CreatedUtc).TotalMinutes);

        return await outbox.QueueAsync(Request(data, EmailKind.RescheduleConfirmation, key,
            new AppointmentChangedEmail(data.Details, by == ChangedBy.Shop)) with
        {
            Secret = data.ManageToken,
            Attachment = Invite(data, appointment, sequence, now),
            SendAfterUtc = SendAfter(by, now)
        }, cancellationToken);
    }

    /// <summary>Cancellation (final, so one per appointment), with a link to book again.</summary>
    public async Task<bool> QueueCancelledAsync(Appointment appointment, ChangedBy by, CancellationToken cancellationToken)
    {
        var now = Now;
        var data = await LoadAsync(appointment, now, cancellationToken);
        if (data is null)
            return false;

        await SupersedePendingAsync(appointment.Id, now, cancellationToken);

        return await outbox.QueueAsync(Request(data, EmailKind.CancellationConfirmation, CancellationKey(appointment.Id),
            new AppointmentCancelledEmail(data.Details with { ChangeDeadlineLocal = null }, by == ChangedBy.Shop)) with
        {
            SendAfterUtc = SendAfter(by, now)
        }, cancellationToken);
    }

    /// <summary>The reminder before the appointment; pointless (given up) once it has started.</summary>
    public async Task<bool> QueueReminderAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        var now = Now;
        var data = await LoadAsync(appointment, now, cancellationToken);
        if (data is null)
            return false;

        return await outbox.QueueAsync(Request(data, EmailKind.Reminder, ReminderKey(appointment.Id, appointment.StartUtc),
            new AppointmentReminderEmail(data.Details)) with
        {
            Secret = data.ManageToken,
            ExpiresUtc = appointment.StartUtc
        }, cancellationToken);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static DateTime? SendAfter(ChangedBy by, DateTime now) => by == ChangedBy.Shop ? now + ShopChangeDelay : null;

    private static EmailRequest Request(EmailData data, EmailKind kind, string key, IEmailModel model) =>
        new(data.ShopId, kind, key, data.Language, data.ToAddress, data.ToName, model) { AppointmentId = data.Details.AppointmentId };

    /// <summary>Change emails for this appointment that have not gone out yet (and no sender is working on) are dropped.</summary>
    private async Task SupersedePendingAsync(int appointmentId, DateTime now, CancellationToken cancellationToken)
    {
        var pending = await db.EmailMessages
            .Where(m => m.AppointmentId == appointmentId && ChangeKinds.Contains(m.Kind)
                && m.SentUtc == null && m.GaveUpUtc == null
                && (m.ClaimedUntilUtc == null || m.ClaimedUntilUtc < now))
            .ToListAsync(cancellationToken);

        foreach (var message in pending)
        {
            message.GaveUpUtc = now;
            message.LastError = "Replaced by a later change.";
            message.ProtectedSecret = null;
        }
    }

    private EmailAttachment Invite(EmailData data, Appointment appointment, int sequence, DateTime now)
    {
        var english = data.Language == Bilingual.English;
        var location = data.ShopAddress is null ? data.ShopName : $"{data.ShopName}, {data.ShopAddress}";
        var content = CalendarFile.Create(appointment.Id, sequence, now, appointment.StartUtc, appointment.EndUtc,
            $"{data.Details.ServiceName} – {data.ShopName}",
            location,
            english ? $"With {data.Details.StaffName}" : $"Me {data.Details.StaffName}");
        return new EmailAttachment(english ? "appointment.ics" : "termini.ics", CalendarFile.ContentType, content);
    }

    /// <summary>Everything the email needs; null when the customer has no email address or the appointment is over.</summary>
    private async Task<EmailData?> LoadAsync(Appointment appointment, DateTime now, CancellationToken cancellationToken)
    {
        if (appointment.StartUtc <= now)
            return null;

        var customer = await db.Customers.AsNoTracking()
            .Where(c => c.Id == appointment.CustomerId)
            .Select(c => new { c.Name, c.Email, c.PreferredLanguage })
            .SingleAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(customer.Email))
            return null;

        var shop = await db.Shops.AsNoTracking()
            .Where(s => s.Id == appointment.ShopId)
            .Select(s => new { s.Name, s.Address, s.TimeZone, s.CancellationCutoffHours })
            .SingleAsync(cancellationToken);
        var service = await db.Services.AsNoTracking()
            .Where(s => s.Id == appointment.ServiceId)
            .Select(s => new { s.Name, s.NameEn })
            .SingleAsync(cancellationToken);
        var staffName = await db.Staff.AsNoTracking()
            .Where(s => s.Id == appointment.StaffId)
            .Select(s => s.DisplayName)
            .SingleAsync(cancellationToken);

        var language = customer.PreferredLanguage == Bilingual.English ? Bilingual.English : Bilingual.Albanian;
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(shop.TimeZone);
        var deadlineUtc = appointment.StartUtc.AddHours(-shop.CancellationCutoffHours);

        var details = new AppointmentEmailDetails(
            appointment.Id,
            customer.Name,
            Bilingual.Pick(service.Name, service.NameEn, language),
            staffName,
            ShopTime.ToLocal(appointment.StartUtc, timeZone),
            ShopTime.ToLocal(appointment.EndUtc, timeZone),
            appointment.PriceAtBooking,
            appointment.Status == AppointmentStatus.Booked && deadlineUtc > now ? ShopTime.ToLocal(deadlineUtc, timeZone) : null);

        return new EmailData(appointment.ShopId, language, customer.Email, customer.Name, appointment.ManageToken,
            shop.Name, shop.Address, details);
    }
}
