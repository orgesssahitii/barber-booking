using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Settings;

public class ServiceSettingsTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private static object NewService(int departmentId = Seed.Men, int[]? staffIds = null, string name = "Rregullim mjekre",
        int duration = 20, int buffer = 5, decimal price = 6.5m, bool showOnWebsite = true, bool isActive = true) => new
    {
        departmentId,
        name,
        nameEn = "Beard trim",
        description = (string?)null,
        descriptionEn = (string?)null,
        durationMinutes = duration,
        bufferAfterMinutes = buffer,
        price,
        showOnWebsite,
        isActive,
        staffIds = staffIds ?? [Seed.Driton]
    };

    [Theory]
    [InlineData(Seed.Vjosa)]   // Reception
    [InlineData(Seed.Driton)]  // Staff
    public async Task Only_the_owner_may_use_the_service_settings(int staffId)
    {
        await using var session = await LoginAsync(staffId);

        await AssertProblemAsync(await session.Client.GetAsync("/api/staff/settings/services", Ct), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/services", NewService()),
            HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/services/{Seed.Haircut}"),
            HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task Owner_adds_a_service_that_appears_on_the_website_and_in_the_calendar()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/services", NewService(staffIds: [Seed.Arben, Seed.Driton]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await JsonAsync(response);
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal([Seed.Arben, Seed.Driton], created.GetProperty("staffIds").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal(6.5m, created.GetProperty("price").GetDecimal());
        Assert.False(created.GetProperty("hasAppointments").GetBoolean());

        var shop = await Client.GetFromJsonAsync<JsonElement>($"/api/public/{Seed.Slug}", Ct);
        var services = shop.GetProperty("departments").EnumerateArray().SelectMany(d => d.GetProperty("services").EnumerateArray());
        Assert.Contains(services, s => s.GetProperty("id").GetInt32() == id);

        var setup = await session.Client.GetFromJsonAsync<JsonElement>("/api/staff/calendar-setup", Ct);
        var driton = setup.GetProperty("staff").EnumerateArray().Single(s => s.GetProperty("id").GetInt32() == Seed.Driton);
        Assert.Contains(id, driton.GetProperty("serviceIds").EnumerateArray().Select(e => e.GetInt32()));
    }

    [Fact]
    public async Task Changes_are_audited_with_the_owners_login_including_the_staff_links()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var ownerUserId = await QueryDbAsync(db => db.Staff.Where(s => s.Id == Seed.Arben).Select(s => s.UserId).SingleAsync(Ct));

        var response = await session.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/services/{Seed.Haircut}",
            NewService(name: "Qethje", duration: 30, buffer: 5, price: 9m, staffIds: [Seed.Arben]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var logs = await QueryDbAsync(db => db.AuditLogs.Where(a => a.UserId != null).ToListAsync(Ct));
        var service = Assert.Single(logs, l => l.EntityName == "Service" && l.Action == AuditAction.Modified);
        Assert.Equal(ownerUserId.ToString(), service.UserId);
        Assert.Contains("\"Price\":9", service.NewValues);
        Assert.Contains("\"Price\":8", service.OldValues);

        // Driton no longer offers a haircut: the join row's removal is in the trail too.
        var link = Assert.Single(logs, l => l.EntityName == "StaffServices" && l.Action == AuditAction.Deleted);
        Assert.Contains($"\"StaffId\":{Seed.Driton}", link.OldValues);
    }

    [Fact]
    public async Task Invalid_services_are_rejected_field_by_field()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/services",
            NewService(name: "  ", duration: 7, buffer: -5, price: 1.234m));
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "service.invalid");
        var errors = problem.GetProperty("errors");
        foreach (var field in new[] { "name", "durationMinutes", "bufferAfterMinutes", "price" })
            Assert.True(errors.TryGetProperty(field, out _), $"No error for {field}: {errors}");
    }

    [Fact]
    public async Task Only_staff_of_the_services_department_can_offer_it()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/services", NewService(staffIds: [Seed.Elira]));
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "service.invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("staffIds", out _));
    }

    [Fact]
    public async Task Another_shops_service_and_department_do_not_exist()
    {
        var second = await TestData.AddSecondShopAsync(Fixture);
        await using var session = await LoginAsync(Seed.Arben);

        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/services/{second.ServiceId}", NewService()),
            HttpStatusCode.NotFound, "service.not_found");
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/services/{second.ServiceId}"),
            HttpStatusCode.NotFound, "service.not_found");

        var otherDepartment = await QueryDbAsync(db => db.Departments.Select(d => d.Id).FirstAsync(Ct), second.ShopId);
        var response = await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/services", NewService(departmentId: otherDepartment, staffIds: []));
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "service.invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("departmentId", out _));

        var list = await session.Client.GetFromJsonAsync<JsonElement>("/api/staff/settings/services", Ct);
        Assert.DoesNotContain(list.GetProperty("services").EnumerateArray(), s => s.GetProperty("id").GetInt32() == second.ServiceId);
    }

    [Fact]
    public async Task A_booked_service_is_never_deleted_but_a_new_one_can_be()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, 8, "044 000 001");
        await using var session = await LoginAsync(Seed.Arben);

        var inUse = await session.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/services/{Seed.Haircut}");
        await AssertProblemAsync(inUse, HttpStatusCode.Conflict, "service.in_use");

        var created = await JsonAsync(await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/services", NewService()));
        var id = created.GetProperty("id").GetInt32();
        var deleted = await session.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/services/{id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await QueryDbAsync(db => db.Services.AnyAsync(s => s.Id == id, Ct)));
    }

    [Fact]
    public async Task Hiding_a_service_removes_it_from_the_website_and_booking()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/services/{Seed.Haircut}",
            NewService(name: "Qethje", duration: 30, price: 8m, staffIds: [Seed.Arben, Seed.Driton], showOnWebsite: false, isActive: false));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var shop = await Client.GetFromJsonAsync<JsonElement>($"/api/public/{Seed.Slug}", Ct);
        var services = shop.GetProperty("departments").EnumerateArray().SelectMany(d => d.GetProperty("services").EnumerateArray());
        Assert.DoesNotContain(services, s => s.GetProperty("id").GetInt32() == Seed.Haircut);
    }

    [Fact]
    public async Task Open_calendars_hear_that_the_setup_changed()
    {
        await using var session = await LoginAsync(Seed.Arben);
        await using var hub = session.CreateHubConnection();
        var received = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.On<JsonElement>("calendarChanged", e => received.TrySetResult(e));
        await hub.StartAsync(Ct);

        await session.SendJsonAsync(HttpMethod.Post, "/api/staff/settings/services", NewService());

        var change = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal("setup.changed", change.GetProperty("kind").GetString());
    }
}
