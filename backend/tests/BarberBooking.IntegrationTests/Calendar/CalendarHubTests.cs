using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.SignalR.Client;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>/hubs/calendar: logged-in staff get a small "calendarChanged" event for their own shop only.</summary>
public class CalendarHubTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /// <summary>Connects and collects every event the hub sends.</summary>
    private static async Task<(HubConnection Connection, EventInbox Inbox)> ConnectAsync(StaffSession session)
    {
        var connection = session.CreateHubConnection();
        var inbox = new EventInbox();
        connection.On<JsonElement>("calendarChanged", inbox.Add);
        await connection.StartAsync(Ct);
        return (connection, inbox);
    }

    [Fact]
    public async Task An_online_booking_reaches_the_shops_calendar()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var (connection, inbox) = await ConnectAsync(vjosa);
        await using var _ = connection;

        var booking = await Client.PostAsJsonAsync($"/api/public/{Seed.Slug}/appointments", new
        {
            serviceId = Seed.Haircut,
            staffId = Seed.Arben,
            startLocal = $"{Seed.Tuesday}T10:00",
            customerName = "Online Customer",
            customerPhone = "044 123 456"
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, booking.StatusCode);

        var change = await inbox.NextAsync(Wait);
        Assert.Equal("appointment.created", change.GetProperty("kind").GetString());
        Assert.Equal("Online", change.GetProperty("source").GetString());
        Assert.Equal([Seed.Arben], change.GetProperty("staffIds").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal([Seed.Tuesday], Strings(change.GetProperty("dates")));
        Assert.True(change.GetProperty("appointmentId").GetInt32() > 0);
        // No personal data in the event: the dashboard reloads through the API, which checks permissions.
        Assert.DoesNotContain("Online Customer", change.GetRawText());
        Assert.DoesNotContain("123", change.GetRawText().Replace(change.GetProperty("appointmentId").GetRawText(), ""));
    }

    [Fact]
    public async Task Staff_changes_are_broadcast_too()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var (connection, inbox) = await ConnectAsync(vjosa);
        await using var _ = connection;

        var added = await QuickAddAsync(vjosa, Seed.Arben, "10:00");
        var id = (await JsonAsync(added)).GetProperty("id").GetInt32();
        var created = await inbox.NextAsync(Wait);
        Assert.Equal("appointment.created", created.GetProperty("kind").GetString());
        Assert.Equal("Phone", created.GetProperty("source").GetString());

        var rowVersion = (await GetAppointmentAsync(vjosa, id)).GetProperty("rowVersion").GetString();
        var moved = await vjosa.SendJsonAsync(HttpMethod.Patch, $"/api/staff/appointments/{id}",
            new { rowVersion, staffId = Seed.Driton, startLocal = "2027-06-09T12:00" });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        var updated = await inbox.NextAsync(Wait);
        Assert.Equal("appointment.updated", updated.GetProperty("kind").GetString());
        // Both columns and both days must redraw: where it was and where it is now.
        Assert.Equal([Seed.Arben, Seed.Driton], updated.GetProperty("staffIds").EnumerateArray().Select(e => e.GetInt32()).Order());
        Assert.Equal([Seed.Tuesday, "2027-06-09"], Strings(updated.GetProperty("dates")).Order());
    }

    [Fact]
    public async Task Another_shop_hears_nothing()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        await StaffSession.CreateLoginAsync(Fixture, other.OwnerStaffId, "besnik@example.test");
        await using var besnik = StaffSession.Create(Fixture);
        await besnik.LoginAsync("besnik@example.test");
        var (theirConnection, theirInbox) = await ConnectAsync(besnik);
        await using var _ = theirConnection;
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var (ourConnection, ourInbox) = await ConnectAsync(vjosa);
        await using var __ = ourConnection;

        Assert.Equal(HttpStatusCode.Created, (await QuickAddAsync(vjosa, Seed.Arben, "10:00")).StatusCode);

        await ourInbox.NextAsync(Wait);                     // our shop got it...
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        Assert.True(theirInbox.IsEmpty);                    // ...the other shop did not
    }

    [Fact]
    public async Task Without_a_login_the_connection_is_refused()
    {
        await using var anonymous = StaffSession.Create(Fixture);
        await using var connection = anonymous.CreateHubConnection();

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    [Fact]
    public async Task A_cross_site_page_cannot_use_the_staff_cookie()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var request = new HttpRequestMessage(HttpMethod.Post, "/hubs/calendar/negotiate?negotiateVersion=1");
        request.Headers.Add("Origin", "https://evil.example");

        var response = await vjosa.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Events arrive on the connection's thread; tests await them in order.</summary>
    private sealed class EventInbox
    {
        private readonly System.Threading.Channels.Channel<JsonElement> _events =
            System.Threading.Channels.Channel.CreateUnbounded<JsonElement>();

        public void Add(JsonElement change) => _events.Writer.TryWrite(change.Clone());

        public bool IsEmpty => !_events.Reader.TryPeek(out _);

        public async Task<JsonElement> NextAsync(TimeSpan timeout)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            cts.CancelAfter(timeout);
            return await _events.Reader.ReadAsync(cts.Token);
        }
    }
}
