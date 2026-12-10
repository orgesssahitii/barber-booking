using System.Net;
using System.Net.Http.Json;
using System.Text;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using BarberBooking.Web.Emails;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Emails;

/// <summary>
/// The customer's emails: confirmation, change, cancellation (by the customer or the shop), reminder.
/// Clock: Monday 7 June 2027, 08:00 in Prishtina. Appointments on Tuesday 8 June (UTC+2).
/// </summary>
public class CustomerEmailTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private DateTime Now => Clock.UtcNow.UtcDateTime;

    private async Task<(int Id, string Token)> BookAsync(
        string time = "10:00", string? email = "besa@example.com", string language = "sq", string day = Seed.Tuesday)
    {
        var response = await Client.PostAsJsonAsync($"/api/public/{Seed.Slug}/appointments", new
        {
            serviceId = Seed.Haircut, staffId = Seed.Arben, startLocal = $"{day}T{time}",
            customerName = "Besa Krasniqi", customerPhone = "044 123 456", customerEmail = email, language
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await JsonAsync(response);
        return (body.GetProperty("appointmentId").GetInt32(), body.GetProperty("manageToken").GetString()!);
    }

    private async Task<HttpResponseMessage> StaffPatchAsync(StaffSession session, int id, object changes)
    {
        var rowVersion = (await GetAppointmentAsync(session, id)).GetProperty("rowVersion").GetString();
        var body = changes.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(changes));
        body["rowVersion"] = rowVersion;
        body["overrideWarnings"] = true;
        return await session.SendJsonAsync(HttpMethod.Patch, $"/api/staff/appointments/{id}", body);
    }

    private Task<int> ScanRemindersAsync() =>
        ReminderService.ScanAsync(Fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), Ct);

    private static string Ics(EmailMessage email) => Encoding.UTF8.GetString(email.AttachmentContent!);

    private async Task<List<EmailMessage>> OutboxOfKindAsync(EmailKind kind) =>
        (await OutboxAsync()).Where(m => m.Kind == kind).ToList();

    // ---------- booking confirmation ----------

    [Fact]
    public async Task An_online_booking_with_an_email_queues_one_confirmation_in_Albanian()
    {
        var (id, token) = await BookAsync();

        var email = Assert.Single(await OutboxAsync());
        Assert.Equal(EmailKind.BookingConfirmation, email.Kind);
        Assert.Equal($"appointment:{id}:confirmation", email.IdempotencyKey);
        Assert.Equal(id, email.AppointmentId);
        Assert.Equal("besa@example.com", email.ToAddress);
        Assert.Equal("sq", email.Language);
        Assert.Equal(Now, email.SendAfterUtc);
        Assert.Equal("Rezervimi u konfirmua: Qethje, 8 qershor, ora 10:00", email.Subject);
        Assert.Contains("Përshëndetje Besa Krasniqi,", email.TextBody);
        Assert.Contains("Shërbimi: Qethje", email.TextBody);
        Assert.Contains("Me: Arben", email.TextBody);
        Assert.Contains("Data: E martë, 8 qershor 2027", email.TextBody);
        Assert.Contains("Ora: 10:00 – 10:30", email.TextBody);
        Assert.Contains("Çmimi: 8 €", email.TextBody);
        Assert.Contains("Adresa: Rr. Fadil Vata 57, Prishtinë", email.TextBody);
        Assert.Contains("https://localhost/sq/rezervimi/[[secret]]", email.TextBody);
        Assert.Contains("deri më 8 qershor, ora 08:00", email.TextBody);   // cutoff 2 hours
        Assert.DoesNotContain(token, email.HtmlBody + email.TextBody);

        // The calendar file: UTC times, a stable UID, no token.
        Assert.Equal("termini.ics", email.AttachmentFileName);
        Assert.StartsWith("text/calendar", email.AttachmentContentType);
        var ics = Ics(email);
        Assert.Contains($"UID:appointment-{id}@barberbooking\r\n", ics);
        Assert.Contains("DTSTART:20270608T080000Z\r\n", ics);
        Assert.Contains("DTEND:20270608T083000Z\r\n", ics);
        Assert.Contains("SUMMARY:Qethje – Olluri Hair\r\n", ics);
        Assert.Contains("LOCATION:Olluri Hair\\, Rr. Fadil Vata 57\\, Prishtinë\r\n", ics);
        Assert.DoesNotContain(token, ics);

        // What the customer receives: their own manage link.
        await ProcessEmailsAsync();
        var sent = Assert.Single(Emails.Sent);
        Assert.Contains($"https://localhost/sq/rezervimi/{token}", sent.TextBody);
        Assert.Contains($"https://localhost/sq/rezervimi/{token}", sent.HtmlBody);
        Assert.Equal("termini.ics", sent.Attachment!.FileName);
    }

    [Fact]
    public async Task A_booking_made_in_English_gets_an_English_confirmation()
    {
        await BookAsync(language: "en");

        var email = Assert.Single(await OutboxAsync());
        Assert.Equal("en", email.Language);
        Assert.Equal("Booking confirmed: Haircut, 8 June at 10:00", email.Subject);
        Assert.Contains("Hi Besa Krasniqi,", email.TextBody);
        Assert.Contains("Date: Tuesday 8 June 2027", email.TextBody);
        Assert.Contains("Price: €8", email.TextBody);
        Assert.Contains("https://localhost/en/booking/[[secret]]", email.TextBody);
        Assert.Equal("appointment.ics", email.AttachmentFileName);
        Assert.Contains("SUMMARY:Haircut – Olluri Hair", Ics(email));
    }

    [Fact]
    public async Task A_booking_without_an_email_queues_nothing()
    {
        await BookAsync(email: null);

        Assert.Empty(await OutboxAsync());
    }

    // ---------- the customer's own changes ----------

    [Fact]
    public async Task Cancelling_by_link_queues_one_cancellation_at_once()
    {
        var (id, token) = await BookAsync();

        for (var i = 0; i < 2; i++)   // cancelling twice is allowed; the email is not repeated
        {
            var response = await Client.PostAsync($"/api/public/appointments/{token}/cancel", null, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var email = Assert.Single(await OutboxOfKindAsync(EmailKind.CancellationConfirmation));
        Assert.Equal($"appointment:{id}:cancelled", email.IdempotencyKey);
        Assert.Equal(Now, email.SendAfterUtc);
        Assert.Equal("Rezervimi u anulua: Qethje, 8 qershor", email.Subject);
        Assert.Contains("Anulimi juaj u ruajt.", email.TextBody);
        Assert.Contains("Rezervo përsëri:\r\nhttps://localhost/sq/rezervo", email.TextBody);
        Assert.Null(email.ProtectedSecret);   // no manage link in a cancellation
        Assert.Null(email.AttachmentContent);
    }

    [Fact]
    public async Task Moving_by_link_queues_a_change_email_with_the_new_time_at_once()
    {
        var (id, token) = await BookAsync();

        var response = await Client.PostAsJsonAsync($"/api/public/appointments/{token}/reschedule",
            new { startLocal = $"{Seed.Tuesday}T14:00", staffId = Seed.Arben }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var email = Assert.Single(await OutboxOfKindAsync(EmailKind.RescheduleConfirmation));
        Assert.Equal(id, email.AppointmentId);
        Assert.Equal(Now, email.SendAfterUtc);
        Assert.Equal("Rezervimi u ndryshua: 8 qershor, ora 14:00", email.Subject);
        Assert.Contains("Ndryshimi juaj u ruajt.", email.TextBody);
        Assert.Contains("Ora: 14:00 – 14:30", email.TextBody);
        Assert.Contains("https://localhost/sq/rezervimi/[[secret]]", email.TextBody);
        var ics = Ics(email);
        Assert.Contains($"UID:appointment-{id}@barberbooking", ics);   // same event, updated
        Assert.Contains("DTSTART:20270608T120000Z", ics);
        Assert.DoesNotContain("SEQUENCE:0", ics);
    }

    // ---------- changes made by the shop ----------

    [Fact]
    public async Task A_cancellation_by_the_shop_is_sent_after_a_minute_with_the_shops_wording()
    {
        var (id, _) = await BookAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(HttpStatusCode.OK, (await StaffPatchAsync(vjosa, id, new { status = "Cancelled" })).StatusCode);

        var email = Assert.Single(await OutboxOfKindAsync(EmailKind.CancellationConfirmation));
        Assert.Equal(Now.AddMinutes(1), email.SendAfterUtc);
        Assert.Contains("Na vjen keq, Olluri Hair duhej ta anulonte këtë termin:", email.TextBody);
        Assert.Contains("Na telefononi nëse doni të gjejmë një kohë tjetër.", email.TextBody);

        await ProcessEmailsAsync();
        Assert.DoesNotContain(Emails.Sent, e => e.Subject.StartsWith("Rezervimi u anulua"));
        Clock.UtcNow = Clock.UtcNow.AddMinutes(1);
        await ProcessEmailsAsync();
        Assert.Contains(Emails.Sent, e => e.Subject == "Rezervimi u anulua: Qethje, 8 qershor");
    }

    [Fact]
    public async Task Two_moves_by_the_shop_within_the_minute_send_one_email_with_the_final_time()
    {
        var (id, _) = await BookAsync();
        await ProcessEmailsAsync();   // the confirmation is out
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(HttpStatusCode.OK, (await StaffPatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T11:00" })).StatusCode);
        Clock.UtcNow = Clock.UtcNow.AddSeconds(20);
        Assert.Equal(HttpStatusCode.OK, (await StaffPatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T14:00" })).StatusCode);

        var changes = await OutboxOfKindAsync(EmailKind.RescheduleConfirmation);
        Assert.Equal(2, changes.Count);
        Assert.NotNull(changes[0].GaveUpUtc);
        Assert.Equal("Replaced by a later change.", changes[0].LastError);
        Assert.Null(changes[1].GaveUpUtc);
        Assert.Contains("Olluri Hair e ndryshoi terminin tuaj.", changes[1].TextBody);

        Clock.UtcNow = Clock.UtcNow.AddMinutes(1);
        await ProcessEmailsAsync();
        var sent = Assert.Single(Emails.Sent, e => e.Subject.StartsWith("Rezervimi u ndryshua"));
        Assert.Equal("Rezervimi u ndryshua: 8 qershor, ora 14:00", sent.Subject);
    }

    [Fact]
    public async Task When_the_customer_cancels_within_the_minute_after_a_shop_move_only_the_cancellation_goes_out()
    {
        var (id, token) = await BookAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(HttpStatusCode.OK, (await StaffPatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T14:00" })).StatusCode);
        Clock.UtcNow = Clock.UtcNow.AddSeconds(30);
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsync($"/api/public/appointments/{token}/cancel", null, Ct)).StatusCode);

        Clock.UtcNow = Clock.UtcNow.AddMinutes(2);
        await ProcessEmailsAsync();

        Assert.Equal(["Rezervimi u konfirmua: Qethje, 8 qershor, ora 10:00", "Rezervimi u anulua: Qethje, 8 qershor"],
            Emails.Sent.Select(e => e.Subject).Order().Reverse().ToArray());
    }

    [Fact]
    public async Task Marking_an_appointment_done_sends_nothing()
    {
        var (id, _) = await BookAsync();
        SetLocalNow(8, 10, 15);
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(HttpStatusCode.OK, (await StaffPatchAsync(vjosa, id, new { status = "Completed" })).StatusCode);

        Assert.Equal([EmailKind.BookingConfirmation], (await OutboxAsync()).Select(m => m.Kind));
    }

    // ---------- reminders ----------

    [Fact]
    public async Task The_reminder_is_queued_24_hours_before_exactly_once_and_sent()
    {
        var (id, token) = await BookAsync();   // Tuesday 10:00, booked 26 hours ahead
        await ProcessEmailsAsync();

        SetLocalNow(7, 9, 59);
        Assert.Equal(0, await ScanRemindersAsync());

        SetLocalNow(7, 10, 0);   // 24 hours before
        Assert.Equal(1, await ScanRemindersAsync());
        Assert.Equal(0, await ScanRemindersAsync());
        Clock.UtcNow = Clock.UtcNow.AddHours(3);
        Assert.Equal(0, await ScanRemindersAsync());

        var reminder = Assert.Single(await OutboxOfKindAsync(EmailKind.Reminder));
        Assert.Equal($"appointment:{id}:reminder:202706080800", reminder.IdempotencyKey);
        Assert.Equal(new DateTime(2027, 6, 8, 8, 0, 0), reminder.ExpiresUtc);   // pointless once it starts
        Assert.Equal("Kujtesë: Qethje, 8 qershor, ora 10:00", reminder.Subject);
        Assert.Contains("Një kujtesë e shkurtër për terminin tuaj:", reminder.TextBody);

        await ProcessEmailsAsync();
        var sent = Assert.Single(Emails.Sent, e => e.Subject.StartsWith("Kujtesë"));
        Assert.Contains($"https://localhost/sq/rezervimi/{token}", sent.TextBody);
    }

    [Fact]
    public async Task A_reminder_is_in_the_customers_language()
    {
        await BookAsync(language: "en");
        SetLocalNow(7, 10, 0);

        await ScanRemindersAsync();

        var reminder = Assert.Single(await OutboxOfKindAsync(EmailKind.Reminder));
        Assert.Equal("en", reminder.Language);
        Assert.Equal("Reminder: Haircut, 8 June at 10:00", reminder.Subject);
    }

    [Fact]
    public async Task Cancelling_before_the_reminder_means_no_reminder()
    {
        var (_, token) = await BookAsync();
        await Client.PostAsync($"/api/public/appointments/{token}/cancel", null, Ct);

        SetLocalNow(7, 10, 0);
        Assert.Equal(0, await ScanRemindersAsync());
        Assert.Empty(await OutboxOfKindAsync(EmailKind.Reminder));
    }

    [Fact]
    public async Task No_reminder_when_booked_less_than_24_hours_before()
    {
        SetLocalNow(7, 12, 0);
        await BookAsync();   // Tuesday 10:00, 22 hours ahead: the confirmation is enough

        SetLocalNow(8, 9, 0);
        Assert.Equal(0, await ScanRemindersAsync());
        Assert.Empty(await OutboxOfKindAsync(EmailKind.Reminder));
    }

    [Fact]
    public async Task No_reminder_for_a_booking_moved_into_the_last_24_hours()
    {
        var (_, token) = await BookAsync(time: "14:00", day: "2027-06-09");   // Wednesday
        SetLocalNow(7, 16, 0);
        var moved = await Client.PostAsJsonAsync($"/api/public/appointments/{token}/reschedule",
            new { startLocal = $"{Seed.Tuesday}T10:00", staffId = Seed.Arben }, Ct);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        SetLocalNow(7, 17, 0);
        Assert.Equal(0, await ScanRemindersAsync());
    }

    [Fact]
    public async Task No_reminders_when_the_shop_turned_them_off()
    {
        await BookAsync();
        await using (var arben = await LoginAsync(Seed.Arben))
        {
            var response = await arben.SendJsonAsync(HttpMethod.Put, "/api/staff/settings",
                new { slotIntervalMinutes = 15, cancellationCutoffHours = 2, reminderHours = 0 });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(0, (await JsonAsync(response)).GetProperty("reminderHours").GetInt32());
        }

        SetLocalNow(7, 10, 0);
        Assert.Equal(0, await ScanRemindersAsync());
    }

    [Fact]
    public async Task The_reminder_time_is_a_shop_setting()
    {
        await BookAsync();
        await using var arben = await LoginAsync(Seed.Arben);
        Assert.Equal(24, (await JsonAsync(await arben.Client.GetAsync("/api/staff/settings", Ct))).GetProperty("reminderHours").GetInt32());

        await AssertProblemAsync(await arben.SendJsonAsync(HttpMethod.Put, "/api/staff/settings",
            new { slotIntervalMinutes = 15, cancellationCutoffHours = 2, reminderHours = 73 }), HttpStatusCode.BadRequest, "settings.invalid");

        // Leaving it out keeps it (older clients).
        await arben.SendJsonAsync(HttpMethod.Put, "/api/staff/settings", new { slotIntervalMinutes = 15, cancellationCutoffHours = 2, reminderHours = 2 });
        var unchanged = await arben.SendJsonAsync(HttpMethod.Put, "/api/staff/settings", new { slotIntervalMinutes = 15, cancellationCutoffHours = 2 });
        Assert.Equal(2, (await JsonAsync(unchanged)).GetProperty("reminderHours").GetInt32());

        SetLocalNow(7, 20, 0);   // 14 hours before: not yet
        Assert.Equal(0, await ScanRemindersAsync());
        SetLocalNow(8, 8, 0);    // 2 hours before
        Assert.Equal(1, await ScanRemindersAsync());
        Assert.Equal(1, await QueryDbAsync(db => db.EmailMessages.CountAsync(m => m.Kind == EmailKind.Reminder)));
    }
}
