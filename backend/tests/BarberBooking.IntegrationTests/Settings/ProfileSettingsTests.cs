using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Settings;

public class ProfileSettingsTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private const string Url = "/api/staff/settings/profile";

    private static object Profile(string? mapLocation = "42.6631, 21.1662", string? tikTok = "https://www.tiktok.com/@ollurihair",
        string? instagram = "https://www.instagram.com/ollurihair.new/") => new
    {
        name = "  Olluri Hair & Beauty ",
        phone = "+383 44 222 333",
        email = "info@ollurihair.example",
        address = "Rr. Agim Ramadani 10, Prishtinë",
        descriptionSq = "Sallon i ri.",
        descriptionEn = "",
        instagramUrl = instagram,
        facebookUrl = "",
        tikTokUrl = tikTok,
        mapLocation,
    };

    /// <summary>The page as text: the encoder writes "+" as &#x2B; and "&" as &amp;.</summary>
    private async Task<string> GetHtmlAsync(string path) =>
        WebUtility.HtmlDecode(await Client.GetStringAsync(path, Ct));

    [Fact]
    public async Task Owner_saves_the_profile_and_the_website_shows_it()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Put, Url,
            Profile(mapLocation: "https://www.google.com/maps/place/Olluri/@42.66,21.16,17z/data=!3m1!4b1!3d42.6631!4d21.1662"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await JsonAsync(response);
        Assert.Equal("Olluri Hair & Beauty", saved.GetProperty("name").GetString());              // trimmed
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("descriptionEn").ValueKind);          // empty = cleared
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("facebookUrl").ValueKind);
        Assert.Equal(42.6631, saved.GetProperty("latitude").GetDouble());
        Assert.Equal(21.1662, saved.GetProperty("longitude").GetDouble());

        var again = await session.Client.GetFromJsonAsync<JsonElement>(Url, Ct);
        Assert.Equal("https://www.tiktok.com/@ollurihair", again.GetProperty("tikTokUrl").GetString());

        // Footer, contact page, map, schema.org: all from the saved profile.
        var contact = await GetHtmlAsync("/sq/kontakti");
        Assert.Contains("Olluri Hair & Beauty", contact);
        Assert.Contains("Rr. Agim Ramadani 10, Prishtinë", contact);
        Assert.Contains("tel:+38344222333", contact);
        Assert.Contains("href=\"https://www.tiktok.com/@ollurihair\"", contact);
        Assert.Contains("href=\"https://www.instagram.com/ollurihair.new/\"", contact);
        Assert.DoesNotContain("facebook.com", contact);
        Assert.Contains("q=42.6631,21.1662", contact);

        var home = await GetHtmlAsync("/en");
        Assert.Contains("\"sameAs\":[\"https://www.instagram.com/ollurihair.new/\",\"https://www.tiktok.com/@ollurihair\"]", home);
        Assert.Contains("\"latitude\":42.6631", home);
        Assert.Contains("Sallon i ri.", home);                                                    // English empty: Albanian fallback
    }

    [Fact]
    public async Task Clearing_the_location_removes_the_map_but_keeps_the_address()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Put, Url, Profile(mapLocation: ""));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await JsonAsync(response);
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("latitude").ValueKind);

        var contact = await GetHtmlAsync("/sq/kontakti");
        Assert.DoesNotContain("<iframe", contact);
        Assert.Contains("Rr. Agim Ramadani 10, Prishtinë", contact);
        // Directions still work: to the address instead of the pin.
        Assert.Contains("maps/dir/?api=1&destination=Olluri%20Hair%20%26%20Beauty%2C%20Rr.%20Agim%20Ramadani", contact);

        var home = await GetHtmlAsync("/sq");
        Assert.DoesNotContain("GeoCoordinates", home);
    }

    [Fact]
    public async Task Bad_values_are_refused_field_by_field()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendJsonAsync(HttpMethod.Put, Url, new
        {
            name = " ",
            phone = "12",
            email = "not-an-email",
            instagramUrl = "javascript:alert(1)",
            facebookUrl = "http://www.facebook.com/ollurihair",
            tikTokUrl = "https://www.tiktok.com.evil.example/@x",
            mapLocation = "https://maps.app.goo.gl/AbCdEf",
            descriptionSq = new string('a', 2001),
        });

        var errors = (await AssertProblemAsync(response, HttpStatusCode.BadRequest, "profile.invalid")).GetProperty("errors");
        foreach (var field in new[] { "name", "phone", "email", "instagramUrl", "facebookUrl", "tikTokUrl", "mapLocation", "descriptionSq" })
            Assert.True(errors.TryGetProperty(field, out _), field);
        Assert.Contains("maps.app.goo.gl", errors.GetProperty("mapLocation")[0].GetString());

        // Nothing was saved.
        var shop = await QueryDbAsync(db => db.Shops.SingleAsync(s => s.Slug == Seed.Slug, Ct));
        Assert.Equal("Olluri Hair", shop.Name);
    }

    [Fact]
    public async Task Changes_are_audited_with_the_owner()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var response = await session.SendJsonAsync(HttpMethod.Put, Url, Profile());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var log = await QueryDbAsync(db => db.AuditLogs
            .Where(a => a.EntityName == "Shop" && a.Action == BarberBooking.Domain.Enums.AuditAction.Modified && a.UserId != null)
            .SingleAsync(Ct));
        Assert.Contains("Olluri Hair & Beauty", log.NewValues);
        Assert.Contains("\"Olluri Hair\"", log.OldValues);
        Assert.Contains("TikTokUrl", log.NewValues);
    }

    [Theory]
    [InlineData(Seed.Driton)]
    [InlineData(Seed.Vjosa)]
    public async Task Only_the_owner_may_read_or_change_it(int staffId)
    {
        await using var session = await LoginAsync(staffId);

        Assert.Equal(HttpStatusCode.Forbidden, (await session.Client.GetAsync(Url, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.SendJsonAsync(HttpMethod.Put, Url, Profile())).StatusCode);
    }

    [Fact]
    public async Task Writes_need_the_antiforgery_token()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.Client.PutAsJsonAsync(Url, Profile(), Ct);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery.invalid");
    }
}
