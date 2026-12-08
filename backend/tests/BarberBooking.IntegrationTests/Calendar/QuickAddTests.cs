using System.Net;
using System.Net.Http.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>POST /api/staff/appointments: bookings taken by phone, Instagram or at the desk.</summary>
public class QuickAddTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    [Fact]
    public async Task Reception_adds_a_phone_booking_for_a_new_customer()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: "044 555 111", name: "Driton Berisha");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await JsonAsync(response);
        var id = body.GetProperty("id").GetInt32();
        Assert.Equal($"/api/staff/appointments/{id}", response.Headers.Location?.OriginalString);
        Assert.Equal(Seed.Arben, body.GetProperty("staffId").GetInt32());
        Assert.Equal("Phone", body.GetProperty("source").GetString());
        Assert.Equal("Booked", body.GetProperty("status").GetString());
        Assert.Equal("2027-06-08T10:00:00+02:00", body.GetProperty("startLocal").GetString());
        Assert.Equal("2027-06-08T10:30:00+02:00", body.GetProperty("endLocal").GetString());
        Assert.True(body.GetProperty("canEdit").GetBoolean());

        var saved = await QueryDbAsync(db => db.Appointments.Include(a => a.Customer).SingleAsync(a => a.Id == id, Ct));
        Assert.Equal("+38344555111", saved.Customer.Phone);
        Assert.Equal("Driton Berisha", saved.Customer.Name);
        Assert.Equal(BookingSource.Phone, saved.Source);
        Assert.Equal(8m, saved.PriceAtBooking);
        Assert.NotNull(saved.CreatedBy);   // the logged-in user, for the audit trail
    }

    [Fact]
    public async Task A_known_phone_number_reuses_the_customer_and_keeps_their_name()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344777666");
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "14:00", phone: "044 777 666", name: null, source: "Instagram");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Seed Customer +38344777666", (await JsonAsync(response)).GetProperty("customerName").GetString());
        Assert.Equal(1, await QueryDbAsync(db => db.Customers.CountAsync(c => c.Phone == "+38344777666", Ct)));
    }

    [Fact]
    public async Task A_new_customer_needs_a_name()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "10:00", name: null);

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "booking.invalid_request");
        Assert.True(problem.GetProperty("errors").TryGetProperty("customerName", out _));
        Assert.Equal(0, await QueryDbAsync(db => db.Appointments.CountAsync(Ct)));
    }

    [Theory]
    [InlineData("Online")]      // online bookings come only through the public booking page
    [InlineData("Teleport")]
    public async Task Only_staff_sources_are_accepted(string source)
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Arben, "10:00", source: source);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("13:30", "outside_hours")]   // Arben's lunch break (shift 09–13, 14–18)
    [InlineData("10:05", "not_offered")]     // free, but not on the 15-minute grid
    public async Task Times_outside_the_normal_rules_need_confirmation(string time, string warning)
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var first = await QuickAddAsync(vjosa, Seed.Arben, time);
        var problem = await AssertProblemAsync(first, HttpStatusCode.Conflict, "booking.needs_confirmation");
        Assert.Contains(warning, Strings(problem.GetProperty("warnings")));
        Assert.Equal(0, await QueryDbAsync(db => db.Appointments.CountAsync(Ct)));

        var confirmed = await QuickAddAsync(vjosa, Seed.Arben, time, overrideWarnings: true);
        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
    }

    [Fact]
    public async Task Soon_today_needs_confirmation_for_the_lead_time()
    {
        SetLocalNow(8, 9, 30);   // Tuesday 09:30; 10:00 is within the 60-minute lead time
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var problem = await AssertProblemAsync(
            await QuickAddAsync(vjosa, Seed.Arben, "10:00"), HttpStatusCode.Conflict, "booking.needs_confirmation");
        Assert.Contains("lead_time", Strings(problem.GetProperty("warnings")));
    }

    [Fact]
    public async Task An_overlap_is_never_allowed_not_even_with_confirmation()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344777666"); // 09:00–09:30
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        foreach (var overrideWarnings in new[] { false, true })
        {
            var response = await QuickAddAsync(vjosa, Seed.Arben, "09:15", overrideWarnings: overrideWarnings);
            var problem = await AssertProblemAsync(response, HttpStatusCode.Conflict, "booking.slot_taken");
            Assert.Contains("overlaps_appointment", Strings(problem.GetProperty("conflicts")));
            Assert.True(problem.GetProperty("availableSlots").GetProperty("slots").GetArrayLength() > 0);
        }
        Assert.Equal(1, await QueryDbAsync(db => db.Appointments.CountAsync(Ct)));
    }

    [Fact]
    public async Task Staff_add_to_their_own_column_only()
    {
        await using var driton = await LoginAsync(Seed.Driton);

        await AssertProblemAsync(await QuickAddAsync(driton, Seed.Arben, "10:00"), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal(HttpStatusCode.Created, (await QuickAddAsync(driton, Seed.Driton, "12:00")).StatusCode);
    }

    [Fact]
    public async Task A_staff_member_who_does_not_offer_the_service_is_refused()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await QuickAddAsync(vjosa, Seed.Elira, "10:00");   // Elira does not cut men's hair

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "booking.invalid_request");
        Assert.True(problem.GetProperty("errors").TryGetProperty("staffId", out _));
    }

    [Fact]
    public async Task Without_the_antiforgery_header_nothing_is_booked()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await vjosa.Client.PostAsJsonAsync("/api/staff/appointments", new
        {
            customerPhone = "044 555 111", customerName = "X", serviceId = Seed.Haircut, staffId = Seed.Arben,
            startLocal = $"{Seed.Tuesday}T10:00", source = "Phone"
        }, Ct);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery.invalid");
    }

    /// <summary>
    /// Ten desks book the same chair at the same moment. The schedule lock makes them take turns, and each one
    /// re-checks the calendar inside the lock, so exactly one wins and the rest get the fresh free times.
    /// </summary>
    [Fact]
    public async Task Parallel_quick_adds_on_the_same_slot_book_it_once()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        await vjosa.SendJsonAsync(HttpMethod.Get, "/api/staff/me");   // fetches the antiforgery token once, before the race

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            QuickAddAsync(vjosa, Seed.Arben, "10:00", phone: $"044 600 {i:000}", name: $"Customer {i}")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var lost in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            await AssertProblemAsync(lost, HttpStatusCode.Conflict, "booking.slot_taken");
        Assert.Equal(1, await QueryDbAsync(db => db.Appointments.CountAsync(a => a.StaffId == Seed.Arben, Ct)));
    }
}
