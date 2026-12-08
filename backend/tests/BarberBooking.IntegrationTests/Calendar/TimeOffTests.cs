using System.Net;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>/api/staff/time-off: staff for themselves, Owner and Reception for anyone.</summary>
public class TimeOffTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private static Task<HttpResponseMessage> AddAsync(StaffSession session, int staffId, string from, string to, string? reason = "Dentist") =>
        session.SendJsonAsync(HttpMethod.Post, "/api/staff/time-off", new
        {
            staffId,
            startLocal = $"{Seed.Tuesday}T{from}",
            endLocal = $"{Seed.Tuesday}T{to}",
            reason
        });

    [Fact]
    public async Task Staff_add_their_own_time_off_and_see_the_bookings_it_affects()
    {
        var clash = await TestData.AddSeedAppointmentAsync(Fixture, Seed.Driton, hourUtc: 12, customerPhone: "+38344000001"); // 14:00
        await using var driton = await LoginAsync(Seed.Driton);

        var response = await AddAsync(driton, Seed.Driton, "14:00", "16:00");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await JsonAsync(response);
        var timeOff = body.GetProperty("timeOff");
        Assert.Equal($"/api/staff/time-off/{timeOff.GetProperty("id").GetInt32()}", response.Headers.Location?.OriginalString);
        Assert.Equal("2027-06-08T14:00:00+02:00", timeOff.GetProperty("startLocal").GetString());
        Assert.Equal("Dentist", timeOff.GetProperty("reason").GetString());
        Assert.Equal([clash], body.GetProperty("affectedAppointments").EnumerateArray().Select(a => a.GetProperty("id").GetInt32()));

        var saved = await QueryDbAsync(db => db.TimeOffs.SingleAsync(Ct));
        Assert.Equal(new DateTime(2027, 6, 8, 12, 0, 0), saved.StartUtc);
    }

    [Fact]
    public async Task Time_off_blocks_quick_add_even_with_confirmation()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        Assert.Equal(HttpStatusCode.Created, (await AddAsync(vjosa, Seed.Arben, "10:00", "12:00")).StatusCode);

        var problem = await AssertProblemAsync(await QuickAddAsync(vjosa, Seed.Arben, "10:30", overrideWarnings: true),
            HttpStatusCode.Conflict, "booking.slot_taken");
        Assert.Contains("time_off", Strings(problem.GetProperty("conflicts")));
    }

    [Fact]
    public async Task Staff_manage_only_their_own_time_off()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var arbens = (await JsonAsync(await AddAsync(vjosa, Seed.Arben, "10:00", "12:00"))).GetProperty("timeOff").GetProperty("id").GetInt32();
        await using var driton = await LoginAsync(Seed.Driton);
        var dritons = (await JsonAsync(await AddAsync(driton, Seed.Driton, "14:00", "15:00"))).GetProperty("timeOff").GetProperty("id").GetInt32();

        await AssertProblemAsync(await AddAsync(driton, Seed.Arben, "15:00", "16:00"), HttpStatusCode.Forbidden, "auth.forbidden");

        var list = (await JsonAsync(await driton.Client.GetAsync($"/api/staff/time-off?from={Seed.Tuesday}", Ct))).EnumerateArray()
            .ToDictionary(t => t.GetProperty("id").GetInt32(), t => t.GetProperty("canEdit").GetBoolean());
        Assert.Equal(new Dictionary<int, bool> { [arbens] = false, [dritons] = true }, list);

        await AssertProblemAsync(await driton.SendJsonAsync(HttpMethod.Delete, $"/api/staff/time-off/{arbens}"),
            HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal(HttpStatusCode.NoContent, (await driton.SendJsonAsync(HttpMethod.Delete, $"/api/staff/time-off/{dritons}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await vjosa.SendJsonAsync(HttpMethod.Delete, $"/api/staff/time-off/{arbens}")).StatusCode);
        Assert.Equal(0, await QueryDbAsync(db => db.TimeOffs.CountAsync(Ct)));
    }

    [Fact]
    public async Task Filters_by_staff_member_and_hides_other_shops()
    {
        await TestData.AddSecondShopAsync(Fixture);   // Besnik has time off on Wednesday 9 June
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        await AddAsync(vjosa, Seed.Arben, "10:00", "12:00");
        await AddAsync(vjosa, Seed.Driton, "14:00", "15:00");

        var week = await vjosa.Client.GetAsync("/api/staff/time-off?from=2027-06-07&to=2027-06-13", Ct);
        Assert.Equal(2, (await JsonAsync(week)).GetArrayLength());
        var arbens = await vjosa.Client.GetAsync($"/api/staff/time-off?from={Seed.Tuesday}&staffId={Seed.Arben}", Ct);
        Assert.Equal(1, (await JsonAsync(arbens)).GetArrayLength());
    }

    [Theory]
    [InlineData("12:00", "10:00")]   // ends before it starts
    [InlineData("10:00", "10:00")]
    public async Task The_end_must_be_after_the_start(string from, string to)
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(vjosa, Seed.Arben, from, to)).StatusCode);
    }

    [Fact]
    public async Task Deleting_unknown_time_off_is_not_found()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        await AssertProblemAsync(await vjosa.SendJsonAsync(HttpMethod.Delete, "/api/staff/time-off/999999"),
            HttpStatusCode.NotFound, "timeoff.not_found");
    }
}
