using System.Net;
using System.Text.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>PATCH /api/staff/appointments/{id}: status changes and moves, with optimistic concurrency.</summary>
public class UpdateAppointmentTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private const string Phone = "+38344000001";

    /// <summary>Arben, Tuesday 09:00–09:30 local.</summary>
    private Task<int> AddArbensAppointmentAsync() =>
        TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: Phone);

    private static async Task<HttpResponseMessage> PatchAsync(StaffSession session, int id, object changes, string? rowVersion = null)
    {
        rowVersion ??= (await GetAppointmentAsync(session, id)).GetProperty("rowVersion").GetString();
        var body = JsonSerializer.SerializeToElement(changes);
        var merged = body.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);
        merged["rowVersion"] = rowVersion;
        return await session.SendJsonAsync(HttpMethod.Patch, $"/api/staff/appointments/{id}", merged);
    }

    private Task<int> NoShowCountAsync() =>
        QueryDbAsync(db => db.Customers.Where(c => c.Phone == Phone).Select(c => c.NoShowCount).SingleAsync(Ct));

    [Fact]
    public async Task No_show_counts_against_the_customer_and_undoing_it_takes_it_back()
    {
        var id = await AddArbensAppointmentAsync();
        SetLocalNow(8, 9, 10);   // the appointment has started
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var noShow = await PatchAsync(vjosa, id, new { status = "NoShow" });
        Assert.Equal(HttpStatusCode.OK, noShow.StatusCode);
        var body = await JsonAsync(noShow);
        Assert.Equal("NoShow", body.GetProperty("status").GetString());
        Assert.Equal(1, body.GetProperty("customerNoShowCount").GetInt32());
        Assert.Equal(1, await NoShowCountAsync());

        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(vjosa, id, new { status = "Booked" })).StatusCode);
        Assert.Equal(0, await NoShowCountAsync());

        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(vjosa, id, new { status = "Completed" })).StatusCode);
        Assert.Equal(AppointmentStatus.Completed,
            await QueryDbAsync(db => db.Appointments.Where(a => a.Id == id).Select(a => a.Status).SingleAsync(Ct)));
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("NoShow")]
    public async Task Done_and_no_show_only_after_the_start(string status)
    {
        var id = await AddArbensAppointmentAsync();   // clock: Monday, the day before
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        await AssertProblemAsync(await PatchAsync(vjosa, id, new { status }), HttpStatusCode.Conflict, "appointment.not_started");
        Assert.Equal(0, await NoShowCountAsync());
    }

    [Fact]
    public async Task Cancelled_is_final()
    {
        var id = await AddArbensAppointmentAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(vjosa, id, new { status = "Cancelled" })).StatusCode);

        await AssertProblemAsync(await PatchAsync(vjosa, id, new { status = "Booked" }), HttpStatusCode.Conflict, "appointment.cancelled");
        await AssertProblemAsync(await PatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T11:00" }),
            HttpStatusCode.Conflict, "appointment.not_booked");
    }

    [Fact]
    public async Task A_stale_row_version_is_refused()
    {
        var id = await AddArbensAppointmentAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var seenByTheSecondDesk = (await GetAppointmentAsync(vjosa, id)).GetProperty("rowVersion").GetString();

        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T11:00" })).StatusCode);
        var late = await PatchAsync(vjosa, id, new { status = "Cancelled" }, seenByTheSecondDesk);

        await AssertProblemAsync(late, HttpStatusCode.Conflict, "appointment.changed_concurrently");
        Assert.Equal(AppointmentStatus.Booked,
            await QueryDbAsync(db => db.Appointments.Where(a => a.Id == id).Select(a => a.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Reception_moves_an_appointment_to_another_staff_member_and_time()
    {
        var id = await AddArbensAppointmentAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await PatchAsync(vjosa, id, new { staffId = Seed.Driton, startLocal = $"{Seed.Tuesday}T12:00" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        Assert.Equal(Seed.Driton, body.GetProperty("staffId").GetInt32());
        Assert.Equal("2027-06-08T12:00:00+02:00", body.GetProperty("startLocal").GetString());
        var saved = await QueryDbAsync(db => db.Appointments.SingleAsync(a => a.Id == id, Ct));
        Assert.Equal(new DateTime(2027, 6, 8, 10, 0, 0), saved.StartUtc);
        Assert.Equal(new DateTime(2027, 6, 8, 10, 30, 0), saved.EndUtc);
    }

    [Fact]
    public async Task A_move_onto_its_own_time_slot_overlapping_itself_is_fine()
    {
        var id = await AddArbensAppointmentAsync();   // 09:00–09:30
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T09:15" })).StatusCode);
    }

    [Fact]
    public async Task A_move_onto_another_appointment_is_refused()
    {
        var id = await AddArbensAppointmentAsync();
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 9, customerPhone: "+38344000002");   // 11:00
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await PatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T11:15", overrideWarnings = true });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "booking.slot_taken");
    }

    [Fact]
    public async Task A_move_outside_the_rules_needs_confirmation()
    {
        var id = await AddArbensAppointmentAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var problem = await AssertProblemAsync(await PatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T13:30" }),
            HttpStatusCode.Conflict, "booking.needs_confirmation");
        Assert.Contains("outside_hours", Strings(problem.GetProperty("warnings")));

        Assert.Equal(HttpStatusCode.OK,
            (await PatchAsync(vjosa, id, new { startLocal = $"{Seed.Tuesday}T13:30", overrideWarnings = true })).StatusCode);
    }

    [Fact]
    public async Task Staff_cannot_touch_a_colleagues_appointment_or_give_theirs_away()
    {
        var arbens = await AddArbensAppointmentAsync();
        var dritons = await TestData.AddSeedAppointmentAsync(Fixture, Seed.Driton, hourUtc: 10, customerPhone: "+38344000002");
        await using var driton = await LoginAsync(Seed.Driton);

        await AssertProblemAsync(await PatchAsync(driton, arbens, new { status = "Cancelled" }), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await PatchAsync(driton, arbens, new { staffId = Seed.Driton, startLocal = $"{Seed.Tuesday}T13:00" }),
            HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await PatchAsync(driton, dritons, new { staffId = Seed.Arben, startLocal = $"{Seed.Tuesday}T10:00" }),
            HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(driton, dritons, new { startLocal = $"{Seed.Tuesday}T15:00" })).StatusCode);
    }

    [Fact]
    public async Task A_move_to_someone_who_does_not_offer_the_service_is_refused()
    {
        var id = await AddArbensAppointmentAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await PatchAsync(vjosa, id, new { staffId = Seed.Elira, startLocal = $"{Seed.Tuesday}T10:00" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("staffId", out _));
    }

    [Fact]
    public async Task Status_and_move_cannot_be_combined()
    {
        var id = await AddArbensAppointmentAsync();
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await PatchAsync(vjosa, id, new { status = "Cancelled", startLocal = $"{Seed.Tuesday}T11:00" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Another_shops_appointment_is_not_found()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await vjosa.SendJsonAsync(HttpMethod.Patch, $"/api/staff/appointments/{other.AppointmentId}",
            new { rowVersion = "AAAAAAAAAAA=", status = "Cancelled" });

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "appointment.not_found");
    }
}
