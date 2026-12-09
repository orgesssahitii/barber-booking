using System.Net;
using System.Text.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>Quick add for someone at the desk who gives no phone number.</summary>
public class WalkInTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    [Fact]
    public async Task A_walk_in_needs_only_a_name_and_is_never_merged_with_anyone()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var first = await QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: null, name: "Burri me kapelë", source: "WalkIn");
        var second = await QuickAddAsync(vjosa, Seed.Arben, "14:00", phone: "  ", name: "Burri me kapelë", source: "WalkIn");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var body = await JsonAsync(first);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("customerPhone").ValueKind);
        Assert.Equal("Burri me kapelë", body.GetProperty("customerName").GetString());
        Assert.Equal("WalkIn", body.GetProperty("source").GetString());

        // Same name, no number: two different customers (nobody can tell they are the same person).
        var customers = await QueryDbAsync(db => db.Customers.Where(c => c.Phone == null).ToListAsync(Ct));
        Assert.Equal(2, customers.Count);
        Assert.All(customers, c => Assert.Equal("Burri me kapelë", c.Name));
    }

    [Fact]
    public async Task A_walk_in_with_a_phone_number_is_found_like_any_other_customer()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344777666");
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "14:00", phone: "044 777 666", name: null, source: "WalkIn");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(1, await QueryDbAsync(db => db.Customers.CountAsync(Ct)));
    }

    [Theory]
    [InlineData("Phone")]
    [InlineData("Instagram")]
    public async Task Phone_and_Instagram_bookings_still_need_a_phone_number(string source)
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: null, name: "Pa numër", source: source);

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "booking.invalid_request");
        Assert.True(problem.GetProperty("errors").TryGetProperty("customerPhone", out _));
        Assert.Equal(0, await QueryDbAsync(db => db.Customers.CountAsync(Ct)));
    }

    [Fact]
    public async Task A_walk_in_without_a_phone_still_needs_a_name()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: "", name: " ", source: "WalkIn");

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "booking.invalid_request");
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("customerName", out _));
        Assert.False(errors.TryGetProperty("customerPhone", out _));
    }

    [Fact]
    public async Task A_wrong_number_is_still_refused_for_a_walk_in()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: "12", name: "Besa", source: "WalkIn");

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "booking.invalid_request");
        Assert.True(problem.GetProperty("errors").TryGetProperty("customerPhone", out _));
    }

    [Fact]
    public async Task Walk_ins_without_a_phone_are_not_offered_in_the_customer_search()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        Assert.Equal(HttpStatusCode.Created,
            (await QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: null, name: "Besa Pa Numër", source: "WalkIn")).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await QuickAddAsync(vjosa, Seed.Arben, "14:00", phone: "044 555 222", name: "Besa Me Numër")).StatusCode);

        var found = await JsonAsync(await vjosa.Client.GetAsync("/api/staff/customers?search=Besa", Ct));

        Assert.Equal(["Besa Me Numër"], found.EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task The_panel_and_calendar_show_a_walk_in_without_a_phone()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        var created = await JsonAsync(await QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: null, name: "Besa", source: "WalkIn"));
        var id = created.GetProperty("id").GetInt32();

        var one = await JsonAsync(await vjosa.Client.GetAsync($"/api/staff/appointments/{id}", Ct));
        Assert.Equal(JsonValueKind.Null, one.GetProperty("customerPhone").ValueKind);
        var day = await JsonAsync(await vjosa.Client.GetAsync(
            $"/api/staff/appointments?from={Seed.Tuesday}&to={Seed.Tuesday}", Ct));
        Assert.Contains(day.EnumerateArray(), a => a.GetProperty("id").GetInt32() == id);

        var saved = await QueryDbAsync(db => db.Appointments.SingleAsync(a => a.Id == id, Ct));
        Assert.Equal(BookingSource.WalkIn, saved.Source);
    }
}
