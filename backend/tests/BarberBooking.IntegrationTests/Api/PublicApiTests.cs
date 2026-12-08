using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Api;

public class PublicApiTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    public async Task Shop_info_returns_both_departments()
    {
        var response = await Client.GetAsync("/api/public/olluri-hair", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shop = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("Olluri Hair", shop.GetProperty("name").GetString());

        var departments = shop.GetProperty("departments").EnumerateArray().ToList();
        Assert.Equal(["Meshkuj", "Femra"], departments.Select(d => d.GetProperty("name").GetString()));
        Assert.Equal(["Men", "Women"], departments.Select(d => d.GetProperty("nameEn").GetString()));
        Assert.All(departments, d => Assert.NotEmpty(d.GetProperty("services").EnumerateArray()));
    }

    [Fact]
    public async Task Shop_info_lists_the_staff_who_offer_each_service()
    {
        var (arbenId, dritonId, eliraId) = await QueryDbAsync(async db =>
        {
            var staff = await db.Staff.ToDictionaryAsync(s => s.DisplayName, s => s.Id);
            return (staff["Arben"], staff["Driton"], staff["Elira"]);
        });

        var shop = await Client.GetFromJsonAsync<JsonElement>("/api/public/olluri-hair", TestContext.Current.CancellationToken);

        var services = shop.GetProperty("departments").EnumerateArray()
            .SelectMany(d => d.GetProperty("services").EnumerateArray())
            .ToDictionary(
                s => s.GetProperty("nameEn").GetString()!,
                s => s.GetProperty("staffIds").EnumerateArray().Select(id => id.GetInt32()).ToList());

        Assert.Equal([arbenId, dritonId], services["Haircut"]);
        Assert.Equal([arbenId], services["Hot towel shave"]);   // Driton does not shave
        Assert.Equal([eliraId], services["Balayage"]);          // Blerta does not do balayage
    }

    [Fact]
    public async Task Unknown_shop_returns_404_problem_details()
    {
        var response = await Client.GetAsync("/api/public/no-such-shop", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.Equal("shop.not_found", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Slots_are_returned_for_a_seeded_weekday()
    {
        // Clock: Monday 7 June 2027. Ask for Tuesday 8 June, a normal working day for both barbers.
        var haircutId = await QueryDbAsync(db => db.Services.Where(s => s.NameEn == "Haircut").Select(s => s.Id).SingleAsync());

        var response = await Client.GetAsync(
            $"/api/public/olluri-hair/slots?serviceId={haircutId}&date=2027-06-08", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        var staff = result.GetProperty("staff").EnumerateArray().ToList();
        Assert.Equal(["Arben", "Driton"], staff.Select(s => s.GetProperty("displayName").GetString()));
        Assert.All(staff, s => Assert.NotEmpty(s.GetProperty("slots").EnumerateArray()));

        var slots = result.GetProperty("slots").EnumerateArray().ToList();
        Assert.Equal("2027-06-08T09:00:00+02:00", slots[0].GetProperty("startLocal").GetString());
        Assert.Equal("2027-06-08T07:00:00Z", slots[0].GetProperty("startUtc").GetString());
    }

    [Fact]
    public async Task Seeded_ids_are_stable_after_each_reset()
    {
        // Respawn reseeds identity columns, so the seed gets the same Ids in every test.
        var shopId = await QueryDbAsync(db => db.Shops.Select(s => s.Id).SingleAsync());
        var firstServiceId = await QueryDbAsync(db => db.Services.MinAsync(s => s.Id));

        Assert.Equal(1, shopId);
        Assert.Equal(1, firstServiceId);
    }
}
