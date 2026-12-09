using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Settings;

public class StaffSettingsTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    internal static object Person(string name = "Gent", string role = "Staff", bool isActive = true,
        int[]? departmentIds = null, int[]? serviceIds = null, object[]? shifts = null) => new
    {
        displayName = name,
        role,
        color = "#0d9488",
        isActive,
        departmentIds = departmentIds ?? [Seed.Men],
        serviceIds = serviceIds ?? [Seed.Haircut],
        workingHours = shifts ?? [Shift("Tuesday", "09:00", "13:00"), Shift("Tuesday", "14:00", "18:00")]
    };

    internal static object Shift(string day, string start, string end) =>
        new { dayOfWeek = day, startTime = start + ":00", endTime = end + ":00" };

    [Fact]
    public async Task Only_the_owner_may_manage_staff()
    {
        await using var session = await LoginAsync(Seed.Vjosa);
        await AssertProblemAsync(await session.Client.GetAsync("/api/staff/settings/staff", Ct), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/staff/{Seed.Vjosa}", Person(role: "Owner")),
            HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task Owner_adds_a_person_with_a_split_shift_who_can_then_be_booked()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/staff", Person());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await JsonAsync(response);
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal("#0D9488", created.GetProperty("color").GetString());
        Assert.Equal(2, created.GetProperty("workingHours").GetArrayLength());
        Assert.Equal("None", created.GetProperty("login").GetProperty("status").GetString());

        var slots = await Client.GetFromJsonAsync<JsonElement>(
            $"/api/public/{Seed.Slug}/slots?serviceId={Seed.Haircut}&staffId={id}&date={Seed.Tuesday}", Ct);
        var times = slots.GetProperty("slots").EnumerateArray().Select(s => s.GetProperty("startLocal").GetString()![11..16]).ToList();
        Assert.Contains("09:00", times);
        Assert.DoesNotContain("13:00", times);   // the break
        Assert.Contains("14:00", times);
    }

    [Fact]
    public async Task Overlapping_shifts_and_foreign_services_are_rejected()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var overlap = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/staff",
            Person(shifts: [Shift("Monday", "09:00", "13:00"), Shift("Monday", "12:00", "18:00")]));
        var problem = await AssertProblemAsync(overlap, HttpStatusCode.BadRequest, "staff.invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("workingHours", out _));

        var badTimes = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/staff",
            Person(name: "", shifts: [Shift("Monday", "13:00", "09:00"), Shift("Friday", "09:07", "12:00")]));
        var errors = (await AssertProblemAsync(badTimes, HttpStatusCode.BadRequest, "staff.invalid")).GetProperty("errors");
        Assert.True(errors.TryGetProperty("displayName", out _));
        Assert.Contains(errors.EnumerateObject(), e => e.Name.StartsWith("workingHours[", StringComparison.Ordinal));

        // A women's service for someone only in the men's department.
        var foreign = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/staff", Person(serviceIds: [Seed.Colouring]));
        Assert.True((await AssertProblemAsync(foreign, HttpStatusCode.BadRequest, "staff.invalid")).GetProperty("errors").TryGetProperty("serviceIds", out _));
    }

    [Fact]
    public async Task The_owner_cannot_demote_or_deactivate_themselves()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var me = (await session.Client.GetFromJsonAsync<JsonElement>("/api/staff/settings/staff", Ct))
            .EnumerateArray().Single(s => s.GetProperty("id").GetInt32() == Seed.Arben);
        Assert.True(me.GetProperty("isCurrentUser").GetBoolean());

        var demote = await session.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/staff/{Seed.Arben}",
            Person(name: "Arben", role: "Staff"));
        Assert.True((await AssertProblemAsync(demote, HttpStatusCode.BadRequest, "staff.invalid")).GetProperty("errors").TryGetProperty("role", out _));

        var deactivate = await session.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/staff/{Seed.Arben}",
            Person(name: "Arben", role: "Owner", isActive: false));
        Assert.True((await AssertProblemAsync(deactivate, HttpStatusCode.BadRequest, "staff.invalid")).GetProperty("errors").TryGetProperty("isActive", out _));
    }

    [Fact]
    public async Task Nobody_is_deactivated_with_bookings_ahead()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Driton, 10, "044 000 002");
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/staff/{Seed.Driton}",
            Person(name: "Driton", isActive: false));
        var problem = await AssertProblemAsync(response, HttpStatusCode.Conflict, "staff.has_future_appointments");
        Assert.Equal(1, problem.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task A_deactivated_person_can_no_longer_log_in()
    {
        await using var driton = await LoginAsync(Seed.Driton);
        await using var owner = await LoginAsync(Seed.Arben);
        var stampBefore = await SecurityStampAsync(Seed.Driton);

        var response = await owner.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/staff/{Seed.Driton}",
            Person(name: "Driton", isActive: false));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Existing sessions end at the next cookie check (security stamp changed); a new login is refused now.
        Assert.NotEqual(stampBefore, await SecurityStampAsync(Seed.Driton));
        await using var again = StaffSession.Create(Fixture);
        var login = await again.PostLoginAsync($"staff{Seed.Driton}@example.test", StaffSession.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);   // the login page again, with the generic error

        var setup = await owner.Client.GetFromJsonAsync<JsonElement>("/api/staff/calendar-setup", Ct);
        Assert.DoesNotContain(setup.GetProperty("staff").EnumerateArray(), s => s.GetProperty("id").GetInt32() == Seed.Driton);
    }

    [Fact]
    public async Task A_role_change_ends_the_persons_sessions()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        await using var owner = await LoginAsync(Seed.Arben);
        var stampBefore = await SecurityStampAsync(Seed.Vjosa);

        var response = await owner.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/staff/{Seed.Vjosa}",
            Person(name: "Vjosa", role: "Staff", departmentIds: [], serviceIds: [], shifts: []));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(stampBefore, await SecurityStampAsync(Seed.Vjosa));
    }

    private Task<string?> SecurityStampAsync(int staffId) =>
        QueryDbAsync(db => db.Staff.Where(s => s.Id == staffId)
            .Join(db.Users, s => s.UserId, u => (int?)u.Id, (_, u) => u.SecurityStamp)
            .SingleAsync(Ct));
}
