using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Api;

/// <summary>View, cancel and reschedule through the customer's manage link. Clock: Monday 7 June 2027, 08:00.</summary>
public class ManageBookingTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Books a haircut on Tuesday through the API and returns the manage token.</summary>
    private async Task<string> BookAsync(string time, int staffId = Seed.Arben, string phone = "044 123 456")
    {
        var response = await Client.PostAsJsonAsync($"/api/public/{Seed.Slug}/appointments", new
        {
            serviceId = Seed.Haircut,
            staffId,
            startLocal = $"{Seed.Tuesday}T{time}",
            customerName = "Besnik Krasniqi",
            customerPhone = phone
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("manageToken").GetString()!;
    }

    private Task<HttpResponseMessage> CancelAsync(string token) =>
        Client.PostAsync($"/api/public/appointments/{token}/cancel", null, Ct);

    private Task<HttpResponseMessage> RescheduleAsync(string token, string startLocal, int? staffId = null) =>
        Client.PostAsJsonAsync($"/api/public/appointments/{token}/reschedule", new { startLocal, staffId }, Ct);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    /// <summary>Sets the test clock to a local time in June 2027 (UTC+2).</summary>
    private void SetLocalNow(int day, int hour, int minute = 0) =>
        Clock.UtcNow = new DateTimeOffset(2027, 6, day, hour, minute, 0, TimeSpan.FromHours(2));

    // ---------- view ----------

    [Fact]
    public async Task Booking_can_be_viewed_by_its_token()
    {
        var token = await BookAsync("10:00");

        var response = await Client.GetAsync($"/api/public/appointments/{token}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal("Booked", body.GetProperty("status").GetString());
        Assert.Equal("Olluri Hair", body.GetProperty("shopName").GetString());
        Assert.Equal("Arben", body.GetProperty("staffName").GetString());
        Assert.Equal("Besnik Krasniqi", body.GetProperty("customerName").GetString());
        Assert.Equal("2027-06-08T10:00:00+02:00", body.GetProperty("startLocal").GetString());
        Assert.True(body.GetProperty("canChange").GetBoolean());
        Assert.Equal("2027-06-08T08:00:00+02:00", body.GetProperty("changeDeadlineLocal").GetString());
        Assert.False(body.TryGetProperty("customerPhone", out _));   // not echoed back
    }

    [Fact]
    public async Task Unknown_token_returns_404()
    {
        var response = await Client.GetAsync("/api/public/appointments/not-a-real-token", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("booking.not_found", (await JsonAsync(response)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await CancelAsync("not-a-real-token")).StatusCode);
    }

    // ---------- cancel ----------

    [Fact]
    public async Task Cancel_before_the_cutoff_cancels_and_frees_the_slot()
    {
        var token = await BookAsync("10:00");

        var response = await CancelAsync(token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal("Cancelled", body.GetProperty("status").GetString());
        Assert.False(body.GetProperty("canChange").GetBoolean());
        Assert.Equal(AppointmentStatus.Cancelled, await QueryDbAsync(db => db.Appointments.Select(a => a.Status).SingleAsync()));

        // 10:00 is offered again.
        var slots = await JsonAsync(await Client.GetAsync(
            $"/api/public/{Seed.Slug}/slots?serviceId={Seed.Haircut}&staffId={Seed.Arben}&date={Seed.Tuesday}", Ct));
        Assert.Contains(slots.GetProperty("slots").EnumerateArray(),
            s => s.GetProperty("startLocal").GetString() == "2027-06-08T10:00:00+02:00");
    }

    [Fact]
    public async Task Cancel_exactly_at_the_cutoff_is_still_allowed()
    {
        var token = await BookAsync("10:00");
        SetLocalNow(8, 8);   // Tuesday 08:00 = exactly 2 hours before

        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(token)).StatusCode);
    }

    [Fact]
    public async Task Cancel_after_the_cutoff_returns_409_and_keeps_the_booking()
    {
        var token = await BookAsync("10:00");
        SetLocalNow(8, 8, 30);   // Tuesday 08:30 = 1.5 hours before

        var response = await CancelAsync(token);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await JsonAsync(response);
        Assert.Equal("booking.cancel_too_late", problem.GetProperty("code").GetString());
        Assert.Equal("2027-06-08T08:00:00+02:00", problem.GetProperty("deadlineLocal").GetString());
        Assert.Equal(AppointmentStatus.Booked, await QueryDbAsync(db => db.Appointments.Select(a => a.Status).SingleAsync()));
    }

    [Fact]
    public async Task Cutoff_is_a_shop_setting()
    {
        var token = await BookAsync("10:00");
        await QueryDbAsync(db => db.Shops.ExecuteUpdateAsync(s => s.SetProperty(x => x.CancellationCutoffHours, 24), Ct));
        SetLocalNow(7, 12);   // Monday 12:00 = 22 hours before

        var response = await CancelAsync(token);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("booking.cancel_too_late", (await JsonAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cancelling_twice_is_not_an_error()
    {
        var token = await BookAsync("10:00");

        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(token)).StatusCode);
        var second = await CancelAsync(token);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("Cancelled", (await JsonAsync(second)).GetProperty("status").GetString());
    }

    // ---------- reschedule ----------

    [Fact]
    public async Task Reschedule_to_a_free_slot_moves_the_booking_and_keeps_token_and_price()
    {
        var token = await BookAsync("10:00");
        var before = await QueryDbAsync(db => db.Appointments.AsNoTracking().SingleAsync());

        var response = await RescheduleAsync(token, $"{Seed.Tuesday}T11:00", Seed.Arben);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("2027-06-08T11:00:00+02:00", (await JsonAsync(response)).GetProperty("startLocal").GetString());
        var after = await QueryDbAsync(db => db.Appointments.AsNoTracking().SingleAsync());
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(token, after.ManageToken);
        Assert.Equal(before.PriceAtBooking, after.PriceAtBooking);
        Assert.Equal(new DateTime(2027, 6, 8, 9, 0, 0), after.StartUtc);
        Assert.Equal(new DateTime(2027, 6, 8, 9, 30, 0), after.EndUtc);
    }

    [Fact]
    public async Task Reschedule_can_overlap_its_own_old_time()
    {
        // 10:00–10:30 -> 10:15–10:45 overlaps the old slot, which must not block itself.
        var token = await BookAsync("10:00");

        var response = await RescheduleAsync(token, $"{Seed.Tuesday}T10:15", Seed.Arben);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ---------- slots while moving a booking ----------

    private async Task<HttpResponseMessage> SlotsAsync(int serviceId, string? token) =>
        await Client.GetAsync(
            $"/api/public/{Seed.Slug}/slots?serviceId={serviceId}&staffId={Seed.Arben}&date={Seed.Tuesday}" +
            (token is null ? "" : $"&token={Uri.EscapeDataString(token)}"), Ct);

    private async Task<List<string>> SlotTimesAsync(int serviceId, string? token)
    {
        var response = await SlotsAsync(serviceId, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await JsonAsync(response)).GetProperty("slots").EnumerateArray()
            .Select(s => s.GetProperty("startLocal").GetString()![11..16])
            .ToList();
    }

    [Fact]
    public async Task Slots_with_the_manage_token_count_the_bookings_own_time_as_free()
    {
        // 10:00–10:30 (+5 buffer) blocks 10:00 and 10:15 for everyone else...
        var token = await BookAsync("10:00");
        var withoutToken = await SlotTimesAsync(Seed.Haircut, token: null);
        Assert.DoesNotContain("10:00", withoutToken);
        Assert.DoesNotContain("10:15", withoutToken);

        // ...but not for the customer moving it: the same times reschedule would accept.
        var withToken = await SlotTimesAsync(Seed.Haircut, token);
        Assert.Contains("10:00", withToken);
        Assert.Contains("10:15", withToken);
    }

    [Fact]
    public async Task Slots_ignore_an_unknown_token_or_one_for_another_service()
    {
        var token = await BookAsync("10:00");
        const int hotTowelShave = 5; // also Arben

        Assert.DoesNotContain("10:00", await SlotTimesAsync(hotTowelShave, token));
        Assert.DoesNotContain("10:00", await SlotTimesAsync(Seed.Haircut, "unknown-token"));
    }

    [Fact]
    public async Task Slots_ignore_the_token_of_a_cancelled_booking_and_reject_an_overlong_one()
    {
        var token = await BookAsync("10:00");
        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(token)).StatusCode);
        Assert.Contains("10:00", await SlotTimesAsync(Seed.Haircut, token)); // free anyway: it is cancelled

        var response = await SlotsAsync(Seed.Haircut, new string('a', 65));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("token", out _));
    }

    [Fact]
    public async Task Reschedule_into_a_taken_slot_returns_409_and_changes_nothing()
    {
        await BookAsync("11:00", phone: "044 000 001");             // someone else at 11:00
        var token = await BookAsync("10:00", phone: "044 000 002");

        var response = await RescheduleAsync(token, $"{Seed.Tuesday}T11:00", Seed.Arben);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await JsonAsync(response);
        Assert.Equal("booking.slot_taken", problem.GetProperty("code").GetString());
        var free = problem.GetProperty("availableSlots").GetProperty("slots").EnumerateArray()
            .Select(s => s.GetProperty("startLocal").GetString()).ToList();
        Assert.DoesNotContain("2027-06-08T11:00:00+02:00", free);
        Assert.Contains("2027-06-08T10:00:00+02:00", free);         // its own current time counts as free

        var startUtc = await QueryDbAsync(db => db.Appointments.Where(a => a.ManageToken == token).Select(a => a.StartUtc).SingleAsync());
        Assert.Equal(new DateTime(2027, 6, 8, 8, 0, 0), startUtc);
    }

    [Fact]
    public async Task Reschedule_with_anyone_keeps_the_current_staff_member_when_free()
    {
        var token = await BookAsync("14:00", staffId: Seed.Driton);

        var response = await RescheduleAsync(token, $"{Seed.Tuesday}T15:00", staffId: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Seed.Driton, (await JsonAsync(response)).GetProperty("staffId").GetInt32());
    }

    [Fact]
    public async Task Reschedule_with_anyone_moves_to_another_barber_when_needed()
    {
        // Arben is at lunch at 13:15; Driton is free then.
        var token = await BookAsync("10:00", staffId: Seed.Arben);

        var response = await RescheduleAsync(token, $"{Seed.Tuesday}T13:15", staffId: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Seed.Driton, (await JsonAsync(response)).GetProperty("staffId").GetInt32());
    }

    [Fact]
    public async Task Reschedule_after_the_cutoff_returns_409()
    {
        var token = await BookAsync("10:00");
        SetLocalNow(8, 9);

        var response = await RescheduleAsync(token, $"{Seed.Tuesday}T16:00", Seed.Arben);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("booking.change_too_late", (await JsonAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cancelled_booking_cannot_be_rescheduled()
    {
        var token = await BookAsync("10:00");
        await CancelAsync(token);

        var response = await RescheduleAsync(token, $"{Seed.Tuesday}T11:00", Seed.Arben);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("booking.not_active", (await JsonAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Reschedule_to_the_past_returns_400()
    {
        var token = await BookAsync("10:00");

        var response = await RescheduleAsync(token, "2027-06-07T07:00", Seed.Arben);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("startLocal", out _));
    }
}
