using System.Net;
using System.Text.Json;
using BarberBooking.IntegrationTests.Infrastructure;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>The /admin page that hosts the React dashboard, and the data it loads first.</summary>
public class DashboardPageTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/day/2027-06-08")]
    [InlineData("/admin/week/2027-06-07?staff=2")]
    public async Task Every_dashboard_path_serves_the_app_page(string path)
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var response = await vjosa.Client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("id=\"admin-root\"", html);
        Assert.Contains("data-api-base=\"/api/staff\"", html);
        Assert.Contains("noindex", html);
    }

    [Fact]
    public async Task The_page_hands_the_app_the_shop_logo_and_its_phone_icon()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);

        var html = await vjosa.Client.GetStringAsync("/admin", Ct);

        // Default brand files (BrandAssets.LogoFor / MarkFor) until the owner uploads a logo.
        foreach (var attribute in new[]
                 {
                     "data-logo-url=\"/images/brand/logo-wordmark.png\"", "data-logo-width=\"507\"", "data-logo-height=\"114\"",
                     "data-logo-mark-url=\"/images/brand/logo-mark.png\"", "data-logo-mark-width=\"290\"", "data-logo-mark-height=\"322\""
                 })
            Assert.Contains(attribute, html);
        Assert.Contains("<meta name=\"theme-color\" content=\"#17171a\" />", html);
    }

    [Fact]
    public async Task Deep_links_need_a_login_and_come_back_after_it()
    {
        await using var anonymous = StaffSession.Create(Fixture);

        var response = await anonymous.Client.GetAsync("/admin/day/2027-06-08", Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sq/hyrje?returnUrl=%2Fadmin%2Fday%2F2027-06-08", response.Headers.Location?.PathAndQuery);
    }

    [Fact]
    public async Task The_page_is_in_the_language_the_user_chose()
    {
        await using var vjosa = await LoginAsync(Seed.Vjosa);
        Assert.Contains("lang=\"sq\"", await vjosa.Client.GetStringAsync("/admin", Ct));

        var set = await vjosa.SendJsonAsync(HttpMethod.Put, "/api/staff/me/language", new { language = "en" });
        Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);

        var html = await vjosa.Client.GetStringAsync("/admin", Ct);
        Assert.Contains("lang=\"en\"", html);
        Assert.Contains("data-language=\"en\"", html);
        Assert.Contains("Loading the calendar", html);
    }

    [Fact]
    public async Task Calendar_setup_has_the_shop_its_departments_services_and_staff()
    {
        await TestData.AddSecondShopAsync(Fixture);
        await using var driton = await LoginAsync(Seed.Driton);

        var response = await driton.Client.GetAsync("/api/staff/calendar-setup", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var setup = await JsonAsync(response);
        Assert.Equal("Europe/Belgrade", setup.GetProperty("shop").GetProperty("timeZone").GetString());
        Assert.Equal(15, setup.GetProperty("shop").GetProperty("slotIntervalMinutes").GetInt32());
        Assert.Equal(2, setup.GetProperty("departments").GetArrayLength());
        Assert.Equal(10, setup.GetProperty("services").GetArrayLength());
        Assert.DoesNotContain(setup.GetProperty("staff").EnumerateArray(), s => s.GetProperty("displayName").GetString() == "Besnik");

        var arben = setup.GetProperty("staff").EnumerateArray().Single(s => s.GetProperty("id").GetInt32() == Seed.Arben);
        Assert.Equal("Owner", arben.GetProperty("role").GetString());
        Assert.Contains(Seed.Haircut, arben.GetProperty("serviceIds").EnumerateArray().Select(e => e.GetInt32()));
        var tuesday = arben.GetProperty("workingHours").EnumerateArray()
            .Where(w => w.GetProperty("dayOfWeek").GetString() == "Tuesday")
            .Select(w => $"{w.GetProperty("startTime").GetString()}-{w.GetProperty("endTime").GetString()}");
        Assert.Equal(["09:00:00-13:00:00", "14:00:00-18:00:00"], tuesday);
        Assert.Equal(JsonValueKind.Array, setup.GetProperty("openingHours").ValueKind);
    }
}
