using System.Net;
using BarberBooking.Domain.Entities;
using BarberBooking.Infrastructure.Persistence;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>GET /api/staff/customers?search=: the quick add's customer lookup.</summary>
public class CustomerSearchTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private static async Task<System.Text.Json.JsonElement[]> SearchAsync(StaffSession session, string search)
    {
        var response = await session.Client.GetAsync($"/api/staff/customers?search={Uri.EscapeDataString(search)}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await JsonAsync(response)).EnumerateArray().ToArray();
    }

    [Fact]
    public async Task Finds_by_name_or_phone_digits_with_last_visit_and_no_shows()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344777666");   // Tue 09:00
        SetLocalNow(9, 12);   // Wednesday: the visit is in the past now
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var byName = Assert.Single(await SearchAsync(vjosa, "seed cust"));
        Assert.Equal("+38344777666", byName.GetProperty("phone").GetString());
        Assert.Equal(0, byName.GetProperty("noShowCount").GetInt32());
        Assert.Equal("2027-06-08T09:00:00+02:00", byName.GetProperty("lastVisitLocal").GetString());

        Assert.Single(await SearchAsync(vjosa, "044 777"));    // as typed at the desk, with the leading 0
        Assert.Single(await SearchAsync(vjosa, "+383 44 777"));
        Assert.Empty(await SearchAsync(vjosa, "x"));            // too short to search
    }

    [Fact]
    public async Task A_future_booking_is_not_a_visit()
    {
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, hourUtc: 7, customerPhone: "+38344777666");
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var customer = Assert.Single(await SearchAsync(vjosa, "777666"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, customer.GetProperty("lastVisitLocal").ValueKind);
    }

    [Fact]
    public async Task Returns_at_most_ten_and_never_another_shops_customers()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);   // "Other Customer"
        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();
            var shopId = await db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync(Ct);
            db.Customers.AddRange(Enumerable.Range(0, 12).Select(i =>
                new Customer { ShopId = shopId, Name = $"Customer {i:00}", Phone = $"+3834410000{i:00}" }));
            await db.SaveChangesAsync(Ct);
        }
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        Assert.Equal(10, (await SearchAsync(vjosa, "customer")).Length);
        Assert.Empty(await SearchAsync(vjosa, "Other Customer"));
        Assert.Empty(await SearchAsync(vjosa, "999888"));
    }
}
