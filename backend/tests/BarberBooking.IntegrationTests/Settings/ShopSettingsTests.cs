using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;

namespace BarberBooking.IntegrationTests.Settings;

public class ShopSettingsTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private static object Day(string day, string open, string close) =>
        new { dayOfWeek = day, openTime = open + ":00", closeTime = close + ":00" };

    [Fact]
    public async Task Owner_changes_rules_and_opening_hours_and_the_website_follows()
    {
        await using var session = await LoginAsync(Seed.Arben);

        // Saturday and Sunday closed, Tuesday opens at 10.
        var response = await session.SendJsonAsync(HttpMethod.Put, "/api/staff/settings", new
        {
            slotIntervalMinutes = 30,
            cancellationCutoffHours = 24,
            openingHours = new[]
            {
                Day("Monday", "09:00", "20:00"), Day("Tuesday", "10:00", "20:00"), Day("Wednesday", "09:00", "20:00"),
                Day("Thursday", "09:00", "20:00"), Day("Friday", "09:00", "20:00")
            }
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var settings = await JsonAsync(response);
        Assert.Equal(30, settings.GetProperty("slotIntervalMinutes").GetInt32());
        Assert.Equal(24, settings.GetProperty("cancellationCutoffHours").GetInt32());
        Assert.Equal(5, settings.GetProperty("openingHours").GetArrayLength());

        var shop = await Client.GetFromJsonAsync<JsonElement>($"/api/public/{Seed.Slug}", Ct);
        Assert.DoesNotContain(shop.GetProperty("openingHours").EnumerateArray(), o => o.GetProperty("dayOfWeek").GetString() == "Saturday");

        var slots = await Client.GetFromJsonAsync<JsonElement>(
            $"/api/public/{Seed.Slug}/slots?serviceId={Seed.Haircut}&staffId={Seed.Arben}&date={Seed.Tuesday}", Ct);
        var first = slots.GetProperty("slots").EnumerateArray().First().GetProperty("startLocal").GetString()!;
        Assert.Equal("10:00", first[11..16]);
    }

    [Fact]
    public async Task Opening_hours_are_validated()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Put, "/api/staff/settings", new
        {
            slotIntervalMinutes = 15,
            cancellationCutoffHours = 2,
            openingHours = new[] { Day("Monday", "09:00", "12:00"), Day("Monday", "13:00", "18:00"), Day("Friday", "18:00", "09:00") }
        });
        var errors = (await AssertProblemAsync(response, HttpStatusCode.BadRequest, "settings.invalid")).GetProperty("errors");
        Assert.True(errors.TryGetProperty("openingHours", out _));                       // Monday twice
        Assert.Contains(errors.EnumerateObject(), e => e.Name.StartsWith("openingHours[", StringComparison.Ordinal));   // Friday backwards
    }
}
