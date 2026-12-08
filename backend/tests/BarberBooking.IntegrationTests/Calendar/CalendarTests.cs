using System.Net;
using System.Text.Json;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>GET /api/staff/appointments: the calendar's days, with filters.</summary>
public class CalendarTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private static async Task<JsonElement[]> GetCalendarAsync(StaffSession session, string query)
    {
        var response = await session.Client.GetAsync($"/api/staff/appointments?{query}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await JsonAsync(response)).EnumerateArray().ToArray();
    }

    [Fact]
    public async Task Lists_a_day_and_filters_by_staff_and_department()
    {
        var arbens = await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344000001");
        var dritons = await TestData.AddSeedAppointmentAsync(Fixture, Seed.Driton, hourUtc: 10, customerPhone: "+38344000002");
        await TestData.AddSecondShopAsync(Fixture);   // same day, other shop: never listed
        var men = await QueryDbAsync(db => db.Services.Where(s => s.Id == Seed.Haircut).Select(s => s.DepartmentId).SingleAsync(Ct));
        var women = await QueryDbAsync(db => db.Departments.Where(d => d.Id != men).Select(d => d.Id).FirstAsync(Ct));
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var day = await GetCalendarAsync(vjosa, $"from={Seed.Tuesday}");
        Assert.Equal([arbens, dritons], day.Select(a => a.GetProperty("id").GetInt32()));
        Assert.Equal("Seed Customer +38344000001", day[0].GetProperty("customerName").GetString());
        Assert.True(day[0].TryGetProperty("rowVersion", out _));

        Assert.Equal([dritons], (await GetCalendarAsync(vjosa, $"from={Seed.Tuesday}&staffId={Seed.Driton}"))
            .Select(a => a.GetProperty("id").GetInt32()));
        Assert.Equal(2, (await GetCalendarAsync(vjosa, $"from={Seed.Tuesday}&departmentId={men}")).Length);
        Assert.Empty(await GetCalendarAsync(vjosa, $"from={Seed.Tuesday}&departmentId={women}"));
        Assert.Empty(await GetCalendarAsync(vjosa, "from=2027-06-09"));
        Assert.Equal(2, (await GetCalendarAsync(vjosa, "from=2027-06-07&to=2027-06-13")).Length);
    }

    [Fact]
    public async Task Staff_see_everyone_but_can_edit_only_their_own()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344000001");
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Driton, hourUtc: 10, customerPhone: "+38344000002");
        await using var driton = await LoginAsync(Seed.Driton);

        var day = await GetCalendarAsync(driton, $"from={Seed.Tuesday}");

        Assert.Equal([false, true], day.Select(a => a.GetProperty("canEdit").GetBoolean()));
    }

    [Fact]
    public async Task Cancelled_appointments_only_on_request()
    {
        var id = await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344000001");
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var current = await GetAppointmentAsync(vjosa, id);
        var cancel = await vjosa.SendJsonAsync(HttpMethod.Patch, $"/api/staff/appointments/{id}",
            new { rowVersion = current.GetProperty("rowVersion").GetString(), status = "Cancelled" });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        Assert.Empty(await GetCalendarAsync(vjosa, $"from={Seed.Tuesday}"));
        Assert.Single(await GetCalendarAsync(vjosa, $"from={Seed.Tuesday}&includeCancelled=true"));
    }

    [Theory]
    [InlineData("", "request.invalid")]
    [InlineData("from=08.06.2027", "request.invalid")]
    [InlineData("from=2027-06-01&to=2027-08-01", "calendar.invalid_range")]   // more than 42 days
    [InlineData("from=2027-06-09&to=2027-06-08", "calendar.invalid_range")]
    public async Task Bad_ranges_are_rejected(string query, string code)
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        await AssertProblemAsync(await vjosa.Client.GetAsync($"/api/staff/appointments?{query}", Ct), HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task An_appointment_of_another_shop_is_not_found()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        await AssertProblemAsync(await vjosa.Client.GetAsync($"/api/staff/appointments/{other.AppointmentId}", Ct),
            HttpStatusCode.NotFound, "appointment.not_found");
    }
}
