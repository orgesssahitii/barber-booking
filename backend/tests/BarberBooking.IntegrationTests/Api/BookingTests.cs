using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Api;

public class BookingTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private const string BookUrl = $"/api/public/{Seed.Slug}/appointments";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object Booking(
        string startLocal,
        int? staffId = Seed.Arben,
        int serviceId = Seed.Haircut,
        string name = "Besnik Krasniqi",
        string phone = "044 123 456",
        string? email = null,
        string? notes = null) =>
        new { serviceId, staffId, startLocal, customerName = name, customerPhone = phone, customerEmail = email, notes };

    private Task<HttpResponseMessage> PostAsync(object body) => Client.PostAsJsonAsync(BookUrl, body, Ct);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    // ---------- happy path ----------

    [Fact]
    public async Task Booking_a_free_slot_returns_201_and_stores_the_appointment()
    {
        // The exact value the slots endpoint returns, offset included.
        var response = await PostAsync(Booking($"{Seed.Tuesday}T10:00:00+02:00",
            email: "besnik@example.com", notes: "First visit"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await JsonAsync(response);
        var token = body.GetProperty("manageToken").GetString()!;
        Assert.Equal($"/api/public/appointments/{token}", response.Headers.Location?.OriginalString);
        Assert.Equal(43, token.Length);
        Assert.Equal("Qethje", body.GetProperty("serviceName").GetString());
        Assert.Equal("Arben", body.GetProperty("staffName").GetString());
        Assert.Equal("2027-06-08T10:00:00+02:00", body.GetProperty("startLocal").GetString());
        Assert.Equal("2027-06-08T10:30:00+02:00", body.GetProperty("endLocal").GetString());
        Assert.Equal(8m, body.GetProperty("price").GetDecimal());

        var stored = await QueryDbAsync(db => db.Appointments.Include(a => a.Customer).SingleAsync());
        Assert.Equal(new DateTime(2027, 6, 8, 8, 0, 0), stored.StartUtc);
        Assert.Equal(new DateTime(2027, 6, 8, 8, 30, 0), stored.EndUtc);   // duration only, buffer is not stored
        Assert.Equal(AppointmentStatus.Booked, stored.Status);
        Assert.Equal(BookingSource.Online, stored.Source);
        Assert.Equal(8m, stored.PriceAtBooking);
        Assert.Equal("First visit", stored.Notes);
        Assert.Equal(token, stored.ManageToken);
        Assert.Equal("+38344123456", stored.Customer.Phone);
        Assert.Equal("besnik@example.com", stored.Customer.Email);
    }

    [Fact]
    public async Task Start_time_without_offset_is_read_as_shop_local_time()
    {
        var response = await PostAsync(Booking($"{Seed.Tuesday}T10:00"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var startUtc = await QueryDbAsync(db => db.Appointments.Select(a => a.StartUtc).SingleAsync());
        Assert.Equal(new DateTime(2027, 6, 8, 8, 0, 0), startUtc);
    }

    [Fact]
    public async Task Same_phone_in_different_formats_is_one_customer()
    {
        var first = await PostAsync(Booking($"{Seed.Tuesday}T10:00", phone: "044 123 456"));
        // 10:35 = right after the first haircut + its 5-minute buffer (slots restart there).
        var second = await PostAsync(Booking($"{Seed.Tuesday}T10:35", phone: "+383 44 123 456", email: "b@example.com"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var customers = await QueryDbAsync(db => db.Customers.ToListAsync());
        var customer = Assert.Single(customers);
        Assert.Equal("+38344123456", customer.Phone);
        Assert.Equal("b@example.com", customer.Email);   // missing email filled in later
        Assert.Equal(2, await QueryDbAsync(db => db.Appointments.CountAsync(a => a.CustomerId == customer.Id)));
    }

    [Fact]
    public async Task Anyone_available_picks_the_staff_member_with_the_fewest_appointments()
    {
        // Arben already has one appointment on Tuesday; at 14:00 both barbers are free.
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(Booking($"{Seed.Tuesday}T16:00", phone: "044 000 001"))).StatusCode);

        var first = await JsonAsync(await PostAsync(Booking($"{Seed.Tuesday}T14:00", staffId: null, phone: "044 000 002")));
        Assert.Equal(Seed.Driton, first.GetProperty("staffId").GetInt32());

        // Driton is now taken at 14:00; Arben is still free then.
        var second = await JsonAsync(await PostAsync(Booking($"{Seed.Tuesday}T14:00", staffId: null, phone: "044 000 003")));
        Assert.Equal(Seed.Arben, second.GetProperty("staffId").GetInt32());

        // Nobody is left at 14:00.
        var third = await PostAsync(Booking($"{Seed.Tuesday}T14:00", staffId: null, phone: "044 000 004"));
        Assert.Equal(HttpStatusCode.Conflict, third.StatusCode);
    }

    // ---------- conflicts ----------

    [Fact]
    public async Task Taken_slot_returns_409_with_fresh_available_slots()
    {
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(Booking($"{Seed.Tuesday}T10:00", phone: "044 000 001"))).StatusCode);

        var response = await PostAsync(Booking($"{Seed.Tuesday}T10:00", phone: "044 000 002"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await JsonAsync(response);
        Assert.Equal("booking.slot_taken", problem.GetProperty("code").GetString());

        var freeStarts = problem.GetProperty("availableSlots").GetProperty("slots").EnumerateArray()
            .Select(s => s.GetProperty("startLocal").GetString()).ToList();
        Assert.NotEmpty(freeStarts);
        Assert.DoesNotContain("2027-06-08T10:00:00+02:00", freeStarts);
        Assert.Contains("2027-06-08T10:35:00+02:00", freeStarts);   // right after 10:00–10:30 + 5 min buffer
    }

    [Fact]
    public async Task Start_that_is_not_a_slot_returns_409()
    {
        // 09:00, 09:15 ... are slots; 09:07 is not, and 07:00 is before opening.
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(Booking($"{Seed.Tuesday}T09:07"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(Booking($"{Seed.Tuesday}T07:00"))).StatusCode);
        Assert.Equal(0, await QueryDbAsync(db => db.Appointments.CountAsync()));
    }

    [Fact]
    public async Task Ten_parallel_requests_for_the_same_slot_book_it_exactly_once()
    {
        var requests = Enumerable.Range(1, 10)
            .Select(i => PostAsync(Booking($"{Seed.Tuesday}T10:00", name: $"Customer {i}", phone: $"044 100 {i:000}")))
            .ToList();

        var responses = await Task.WhenAll(requests);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await QueryDbAsync(db => db.Appointments.CountAsync()));
    }

    [Fact]
    public async Task Ten_parallel_anyone_available_requests_never_double_book_a_barber()
    {
        // Two barbers are free at 14:00, so exactly two of ten requests can succeed, one per barber.
        var responses = await Task.WhenAll(Enumerable.Range(1, 10)
            .Select(i => PostAsync(Booking($"{Seed.Tuesday}T14:00", staffId: null, phone: $"044 200 {i:000}"))));

        Assert.Equal(2, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(8, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var staffIds = await QueryDbAsync(db => db.Appointments.Select(a => a.StaffId).OrderBy(id => id).ToListAsync());
        Assert.Equal([Seed.Arben, Seed.Driton], staffIds);
    }

    // ---------- validation ----------

    [Theory]
    [InlineData(null, "sq")]   // older clients send no language: the shop's default
    [InlineData("en", "en")]
    [InlineData("EN", "en")]
    public async Task Booking_stores_the_language_the_customer_booked_in(string? language, string expected)
    {
        var response = await PostAsync(new
        {
            serviceId = Seed.Haircut, staffId = Seed.Arben, startLocal = $"{Seed.Tuesday}T10:00",
            customerName = "Besa", customerPhone = "044 123 456", language
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(expected, await QueryDbAsync(db => db.Customers.Select(c => c.PreferredLanguage).SingleAsync()));
    }

    [Fact]
    public async Task A_later_booking_in_another_language_updates_the_customers_language()
    {
        var first = await PostAsync(new
        {
            serviceId = Seed.Haircut, staffId = Seed.Arben, startLocal = $"{Seed.Tuesday}T10:00",
            customerName = "Besa", customerPhone = "044 123 456", language = "en"
        });
        var second = await PostAsync(new
        {
            serviceId = Seed.Haircut, staffId = Seed.Arben, startLocal = $"{Seed.Tuesday}T14:00",   // start of Arben's second shift
            customerName = "Besa", customerPhone = "044 123 456", language = "sq"
        });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal("sq", await QueryDbAsync(db => db.Customers.Select(c => c.PreferredLanguage).SingleAsync()));
    }

    [Fact]
    public async Task An_unknown_language_returns_400()
    {
        var response = await PostAsync(new
        {
            serviceId = Seed.Haircut, staffId = Seed.Arben, startLocal = $"{Seed.Tuesday}T10:00",
            customerName = "Besa", customerPhone = "044 123 456", language = "de"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("language", out _));
    }

    [Fact]
    public async Task Online_bookings_always_need_a_phone_number()
    {
        var response = await PostAsync(Booking($"{Seed.Tuesday}T10:00", phone: ""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("customerPhone", out _));
        Assert.Equal(0, await QueryDbAsync(db => db.Customers.CountAsync(Ct)));
    }

    [Fact]
    public async Task Missing_name_and_invalid_phone_return_400_per_field()
    {
        var response = await PostAsync(Booking($"{Seed.Tuesday}T10:00", name: " ", phone: "12345"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await JsonAsync(response)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("customerName", out _));
        Assert.True(errors.TryGetProperty("customerPhone", out _));
    }

    [Theory]
    [InlineData("2027-06-07T07:00", "booking.start_in_past")]          // clock is Monday 08:00
    [InlineData("2027-07-06T10:00", "booking.start_too_far")]          // 29 days ahead
    [InlineData("2027-06-08T10:00:00+01:00", "booking.start_offset_mismatch")]   // shop is +02:00 in June
    public async Task Start_time_rules_return_400(string startLocal, string expectedCode)
    {
        var response = await PostAsync(Booking(startLocal));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await JsonAsync(response);
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("startLocal", out _));
    }

    [Fact]
    public async Task Unparseable_start_returns_400()
    {
        var response = await PostAsync(Booking("next tuesday"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await JsonAsync(response)).GetProperty("errors").TryGetProperty("startLocal", out _));
    }

    [Fact]
    public async Task Unknown_shop_service_or_staff_returns_404()
    {
        var unknownShop = await Client.PostAsJsonAsync("/api/public/nope/appointments", Booking($"{Seed.Tuesday}T10:00"), Ct);
        var unknownService = await PostAsync(Booking($"{Seed.Tuesday}T10:00", serviceId: 999));
        var staffWithoutService = await PostAsync(Booking($"{Seed.Tuesday}T10:00", serviceId: Seed.Colouring, staffId: Seed.Arben));

        Assert.Equal(HttpStatusCode.NotFound, unknownShop.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownService.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, staffWithoutService.StatusCode);
    }
}
