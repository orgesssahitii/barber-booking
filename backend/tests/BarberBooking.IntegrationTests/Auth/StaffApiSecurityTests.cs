using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Auth;

/// <summary>/api/staff: 401 without a login, 403 for the wrong role, 400 without the antiforgery header.</summary>
public class StaffApiSecurityTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Headers.Location);   // never a redirect to the login page
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.GetProperty("code").GetString());
    }

    private static HttpRequestMessage SetLanguage(string language, string? xsrfToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/staff/me/language")
        {
            Content = JsonContent.Create(new { language })
        };
        if (xsrfToken is not null)
            request.Headers.Add("X-XSRF-TOKEN", xsrfToken);
        return request;
    }

    [Theory]
    [InlineData("GET", "/api/staff/me")]
    [InlineData("GET", "/api/staff/settings")]
    [InlineData("PUT", "/api/staff/me/language")]
    public async Task Logged_out_requests_get_401_problem_details(string method, string path)
    {
        await using var session = StaffSession.Create(Fixture);

        var response = await session.Client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method == "GET" ? null : JsonContent.Create(new { language = "en" })
        }, Ct);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData(Seed.Vjosa, "Reception")]
    [InlineData(Seed.Driton, "Staff")]
    public async Task Only_the_owner_may_read_settings(int staffId, string role)
    {
        await StaffSession.CreateLoginAsync(Fixture, staffId, "someone@example.test");
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync("someone@example.test");

        var me = await session.Client.GetFromJsonAsync<JsonElement>("/api/staff/me", Ct);
        Assert.Equal(role, me.GetProperty("role").GetString());

        await AssertProblemAsync(await session.Client.GetAsync("/api/staff/settings", Ct), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task Owner_reads_settings()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Arben, "arben@example.test");
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync("arben@example.test");

        var settings = await session.Client.GetFromJsonAsync<JsonElement>("/api/staff/settings", Ct);

        Assert.Equal(Seed.Slug, settings.GetProperty("slug").GetString());
        Assert.Equal(15, settings.GetProperty("slotIntervalMinutes").GetInt32());
    }

    [Fact]
    public async Task Writes_need_the_antiforgery_header()
    {
        var userId = await StaffSession.CreateLoginAsync(Fixture, Seed.Arben, "arben@example.test");
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync("arben@example.test");

        // Logged in, cookie sent, but no header: what a forged cross-site request looks like.
        await AssertProblemAsync(await session.Client.SendAsync(SetLanguage("en"), Ct), HttpStatusCode.BadRequest, "antiforgery.invalid");
        await AssertProblemAsync(await session.Client.SendAsync(SetLanguage("en", "made-up-token"), Ct), HttpStatusCode.BadRequest, "antiforgery.invalid");
        Assert.Null(await QueryDbAsync(db => db.Users.Where(u => u.Id == userId).Select(u => u.PreferredLanguage).SingleAsync(Ct)));

        var token = await session.GetApiTokenAsync();
        var response = await session.Client.SendAsync(SetLanguage("en", token), Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("en", await QueryDbAsync(db => db.Users.Where(u => u.Id == userId).Select(u => u.PreferredLanguage).SingleAsync(Ct)));
        var me = await session.Client.GetFromJsonAsync<JsonElement>("/api/staff/me", Ct);
        Assert.Equal("en", me.GetProperty("language").GetString());
    }

    [Fact]
    public async Task An_antiforgery_token_only_works_for_the_user_it_was_issued_to()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Arben, "arben@example.test");
        await StaffSession.CreateLoginAsync(Fixture, Seed.Vjosa, "vjosa@example.test");
        await using var arben = StaffSession.Create(Fixture);
        await using var vjosa = StaffSession.Create(Fixture);
        await arben.LoginAsync("arben@example.test");
        await vjosa.LoginAsync("vjosa@example.test");

        var vjosasToken = await vjosa.GetApiTokenAsync();

        await AssertProblemAsync(await arben.Client.SendAsync(SetLanguage("en", vjosasToken), Ct), HttpStatusCode.BadRequest, "antiforgery.invalid");
    }

    [Fact]
    public async Task Invalid_language_is_a_validation_problem()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Arben, "arben@example.test");
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync("arben@example.test");

        var response = await session.Client.SendAsync(SetLanguage("de", await session.GetApiTokenAsync()), Ct);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "language.invalid");
    }
}
