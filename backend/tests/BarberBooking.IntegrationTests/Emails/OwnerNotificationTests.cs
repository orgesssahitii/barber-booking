using System.Net;
using System.Net.Http.Json;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Emails;

/// <summary>"Email me about new online bookings" (owner setting, off by default).</summary>
public class OwnerNotificationTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private static readonly string OwnerEmail = $"staff{Seed.Arben}@example.test";   // LoginAsync's address

    private async Task<int> BookOnlineAsync(string time = "10:00", string? email = "besa@example.com", int? staffId = Seed.Arben)
    {
        var response = await Client.PostAsJsonAsync($"/api/public/{Seed.Slug}/appointments", new
        {
            serviceId = Seed.Haircut, staffId, startLocal = $"{Seed.Tuesday}T{time}",
            customerName = "Besa Krasniqi", customerPhone = "044 123 456", customerEmail = email,
            notes = "Pak më shkurt anash", language = "en"
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await JsonAsync(response)).GetProperty("appointmentId").GetInt32();
    }

    private static async Task SetNotifyAsync(StaffSession owner, bool? notify)
    {
        var response = await owner.SendJsonAsync(HttpMethod.Put, "/api/staff/settings", new
        {
            slotIntervalMinutes = 15, cancellationCutoffHours = 2, notifyMeOfOnlineBookings = notify
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<List<EmailMessage>> OwnerEmailsAsync() =>
        (await OutboxAsync()).Where(m => m.Kind == EmailKind.OwnerNewBooking).ToList();

    [Fact]
    public async Task It_is_off_by_default()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        var settings = await JsonAsync(await owner.Client.GetAsync("/api/staff/settings", Ct));
        Assert.False(settings.GetProperty("notifyMeOfOnlineBookings").GetBoolean());

        await BookOnlineAsync();

        Assert.Empty(await OwnerEmailsAsync());
    }

    [Fact]
    public async Task An_owner_who_turned_it_on_gets_a_short_email_with_a_link_to_the_booking()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        await SetNotifyAsync(owner, true);
        var settings = await JsonAsync(await owner.Client.GetAsync("/api/staff/settings", Ct));
        Assert.True(settings.GetProperty("notifyMeOfOnlineBookings").GetBoolean());

        var id = await BookOnlineAsync();

        var email = Assert.Single(await OwnerEmailsAsync());
        Assert.Equal(OwnerEmail, email.ToAddress);
        Assert.Equal($"appointment:{id}:owner:{Seed.Arben}", email.IdempotencyKey);
        Assert.Equal(id, email.AppointmentId);
        Assert.Equal(Seed.Arben, email.StaffId);
        Assert.Equal("sq", email.Language);   // the owner's dashboard language, not the customer's (en)
        Assert.Null(email.ProtectedSecret);   // no secret: the dashboard needs a login
        Assert.Equal(new DateTime(2027, 6, 8, 8, 0, 0), email.ExpiresUtc);   // 10:00 local = the start
        Assert.Equal("Rezervim i ri online: Besa Krasniqi, 8 qershor, ora 10:00", email.Subject);
        Assert.Contains("Klienti: Besa Krasniqi", email.TextBody);
        Assert.Contains("Telefoni: +38344123456", email.TextBody);
        Assert.Contains("Emaili: besa@example.com", email.TextBody);
        Assert.Contains("Shërbimi: Qethje", email.TextBody);
        Assert.Contains("Ora: 10:00 – 10:30", email.TextBody);
        Assert.Contains("Shënime: Pak më shkurt anash", email.TextBody);
        Assert.Contains($"https://localhost/admin/day/2027-06-08?appointment={id}", email.TextBody);
        Assert.Contains($"href=\"https://localhost/admin/day/2027-06-08?appointment={id}\"", email.HtmlBody);

        // It goes out like any other email; the customer's confirmation is separate.
        await ProcessEmailsAsync();
        Assert.Contains(Emails.Sent, m => m.ToAddress == OwnerEmail);
        Assert.Contains(Emails.Sent, m => m.ToAddress == "besa@example.com");
    }

    [Fact]
    public async Task The_email_follows_the_owners_dashboard_language()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        await SetNotifyAsync(owner, true);
        Assert.Equal(HttpStatusCode.NoContent,
            (await owner.SendJsonAsync(HttpMethod.Put, "/api/staff/me/language", new { language = "en" })).StatusCode);

        await BookOnlineAsync();

        var email = Assert.Single(await OwnerEmailsAsync());
        Assert.Equal("en", email.Language);
        Assert.Equal("New online booking: Besa Krasniqi, 8 June at 10:00", email.Subject);
        Assert.Contains("Open in the calendar", email.TextBody);
    }

    [Fact]
    public async Task It_comes_also_when_the_customer_gave_no_email()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        await SetNotifyAsync(owner, true);

        await BookOnlineAsync(email: null);

        var email = Assert.Single(await OutboxAsync());   // no confirmation (no address), just the owner's
        Assert.Equal(EmailKind.OwnerNewBooking, email.Kind);
        Assert.DoesNotContain("Emaili:", email.TextBody);
    }

    [Fact]
    public async Task Bookings_added_by_staff_send_nothing()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        await SetNotifyAsync(owner, true);

        Assert.Equal(HttpStatusCode.Created, (await QuickAddAsync(owner, Seed.Arben, "10:00")).StatusCode);

        Assert.Empty(await OwnerEmailsAsync());
    }

    [Fact]
    public async Task Omitting_the_setting_keeps_it_and_turning_it_off_stops_the_emails()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        await SetNotifyAsync(owner, true);
        await SetNotifyAsync(owner, null);   // an older page that does not know the field
        Assert.True(await QueryDbAsync(db => db.Staff.Where(s => s.Id == Seed.Arben).Select(s => s.NotifyOfOnlineBookings).SingleAsync(Ct)));

        await SetNotifyAsync(owner, false);
        await BookOnlineAsync();

        Assert.Empty(await OwnerEmailsAsync());
    }

    [Fact]
    public async Task Only_active_owners_with_a_login_get_it()
    {
        // Driton (Staff role) with the flag set somehow, and an inactive owner: neither is emailed.
        await StaffSession.CreateLoginAsync(Fixture, Seed.Driton, "driton@example.test");
        await using var owner = await LoginAsync(Seed.Arben);
        await SetNotifyAsync(owner, true);
        await QueryDbAsync(db => db.Staff.Where(s => s.Id == Seed.Driton)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.NotifyOfOnlineBookings, true), Ct));

        await BookOnlineAsync();
        Assert.Equal([OwnerEmail], (await OwnerEmailsAsync()).Select(m => m.ToAddress));

        await QueryDbAsync(db => db.Staff.Where(s => s.Id == Seed.Arben)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.IsActive, false), Ct));
        await BookOnlineAsync("14:00", staffId: null);   // anyone: Arben no longer takes bookings
        Assert.Single(await OwnerEmailsAsync());   // still only the first one
    }
}
