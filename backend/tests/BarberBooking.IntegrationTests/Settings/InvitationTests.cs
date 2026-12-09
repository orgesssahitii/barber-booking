using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Settings;

public class InvitationTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private const string NewPassword = "a new and long password";

    private static async Task<(string Url, string Token, JsonElement Body)> InviteAsync(
        StaffSession owner, int staffId, string email = "elira@example.test", string language = "sq")
    {
        var response = await owner.SendJsonAsync(HttpMethod.Post, $"/api/staff/settings/staff/{staffId}/invitation", new { email, language });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var body = await JsonAsync(response);
        var url = body.GetProperty("url").GetString()!;
        return (url, url[(url.IndexOf("?token=", StringComparison.Ordinal) + 7)..], body);
    }

    private static string PathOf(string url) => new Uri(url).PathAndQuery;

    /// <summary>Opens the link and posts the form, like the invited person's browser.</summary>
    private static async Task<HttpResponseMessage> AcceptAsync(StaffSession browser, string url, string password, string? confirm = null)
    {
        var path = PathOf(url);
        var formToken = await browser.GetFormTokenAsync(path);
        var token = path[(path.IndexOf("?token=", StringComparison.Ordinal) + 7)..];
        return await browser.Client.PostAsync(path[..path.IndexOf('?', StringComparison.Ordinal)], new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = formToken,
            ["Token"] = token,
            ["Password"] = password,
            ["ConfirmPassword"] = confirm ?? password
        }));
    }

    [Fact]
    public async Task Invited_person_sets_a_password_and_is_logged_in()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        var (url, _, body) = await InviteAsync(owner, Seed.Elira);

        Assert.StartsWith("https://localhost/sq/ftesa?token=", url);
        Assert.Equal(TestClock.DefaultNow.UtcDateTime.AddHours(48), body.GetProperty("expiresUtc").GetDateTime());
        var login = body.GetProperty("staff").GetProperty("login");
        Assert.Equal("Invited", login.GetProperty("status").GetString());
        Assert.Equal("elira@example.test", login.GetProperty("email").GetString());

        await using var browser = StaffSession.Create(Fixture);
        var page = await browser.Client.GetAsync(PathOf(url), Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
        var html = await page.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Elira", html);
        Assert.Contains("noindex", html);

        var accepted = await AcceptAsync(browser, url, NewPassword);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Equal("/admin", accepted.Headers.Location?.OriginalString);

        var me = await browser.Client.GetFromJsonAsync<JsonElement>("/api/staff/me", Ct);
        Assert.Equal(Seed.Elira, me.GetProperty("staffId").GetInt32());
        Assert.Equal("sq", me.GetProperty("language").GetString());   // the language of the link's page

        // Later on, the normal login works with the new password.
        await using var later = StaffSession.Create(Fixture);
        await later.LoginAsync("elira@example.test", NewPassword);
    }

    [Fact]
    public async Task A_link_works_once()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        var (url, _, _) = await InviteAsync(owner, Seed.Elira);
        await using var browser = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.Redirect, (await AcceptAsync(browser, url, NewPassword)).StatusCode);

        await using var attacker = StaffSession.Create(Fixture);
        var again = await attacker.Client.GetAsync(PathOf(url), Ct);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Contains("href=\"/sq/harrova-fjalekalimin\"", await again.Content.ReadAsStringAsync(Ct));   // ask for a new link
    }

    [Fact]
    public async Task A_link_expires_after_48_hours()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        var (url, _, _) = await InviteAsync(owner, Seed.Elira);

        Clock.UtcNow = TestClock.DefaultNow.AddHours(48).AddMinutes(1);
        await using var browser = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.Client.GetAsync(PathOf(url), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_new_link_replaces_the_old_one_and_a_link_can_be_revoked()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        var (first, _, _) = await InviteAsync(owner, Seed.Elira);
        var (second, _, _) = await InviteAsync(owner, Seed.Elira, language: "en");
        Assert.Contains("/en/invite?token=", second);

        await using var browser = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.Client.GetAsync(PathOf(first), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.Client.GetAsync(PathOf(second), Ct)).StatusCode);

        var revoked = await owner.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/staff/{Seed.Elira}/invitation");
        Assert.Equal("None", (await JsonAsync(revoked)).GetProperty("login").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await browser.Client.GetAsync(PathOf(second), Ct)).StatusCode);
    }

    [Fact]
    public async Task Only_a_hash_of_the_secret_is_stored()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        var (_, token, _) = await InviteAsync(owner, Seed.Elira);

        var stored = await QueryDbAsync(db => db.StaffInvitations.Select(i => i.TokenHash).SingleAsync(Ct));
        Assert.Equal(SHA256.HashData(Base64Url.DecodeFromChars(token)), stored);

        var audit = await QueryDbAsync(db => db.AuditLogs.Where(a => a.EntityName == "StaffInvitation").Select(a => a.NewValues).SingleAsync(Ct));
        Assert.DoesNotContain("TokenHash", audit);
        Assert.DoesNotContain(token, audit);
    }

    [Fact]
    public async Task A_weak_password_or_a_typo_keeps_the_link_open()
    {
        await using var owner = await LoginAsync(Seed.Arben);
        var (url, _, _) = await InviteAsync(owner, Seed.Elira);
        await using var browser = StaffSession.Create(Fixture);

        var weak = await AcceptAsync(browser, url, "short");
        Assert.Equal(HttpStatusCode.OK, weak.StatusCode);
        Assert.Contains("10", await weak.Content.ReadAsStringAsync(Ct));

        var typo = await AcceptAsync(browser, url, NewPassword, NewPassword + "x");
        Assert.Equal(HttpStatusCode.OK, typo.StatusCode);

        Assert.Equal(HttpStatusCode.Redirect, (await AcceptAsync(browser, url, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_link_for_someone_with_a_login_resets_their_password()
    {
        await using var driton = await LoginAsync(Seed.Driton);
        await using var owner = await LoginAsync(Seed.Arben);
        var (url, _, body) = await InviteAsync(owner, Seed.Driton, email: $"staff{Seed.Driton}@example.test");
        Assert.Equal("Active", body.GetProperty("staff").GetProperty("login").GetProperty("status").GetString());

        await using var browser = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.Redirect, (await AcceptAsync(browser, url, NewPassword)).StatusCode);

        await using var oldPassword = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.OK, (await oldPassword.PostLoginAsync($"staff{Seed.Driton}@example.test", StaffSession.Password)).StatusCode);
    }

    [Fact]
    public async Task Links_are_refused_for_a_taken_email_an_inactive_person_or_yourself()
    {
        await using var driton = await LoginAsync(Seed.Driton);
        await using var owner = await LoginAsync(Seed.Arben);

        var taken = await owner.SendJsonAsync(HttpMethod.Post, $"/api/staff/settings/staff/{Seed.Elira}/invitation",
            new { email = $"staff{Seed.Driton}@example.test" });
        await AssertProblemAsync(taken, HttpStatusCode.Conflict, "staff.email_taken");

        var self = await owner.SendJsonAsync(HttpMethod.Post, $"/api/staff/settings/staff/{Seed.Arben}/invitation",
            new { email = "arben@example.test" });
        await AssertProblemAsync(self, HttpStatusCode.Conflict, "invitation.self");

        var invalid = await owner.SendJsonAsync(HttpMethod.Post, $"/api/staff/settings/staff/{Seed.Elira}/invitation", new { email = "not-an-email" });
        await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invitation.invalid");

        await owner.SendJsonAsync(HttpMethod.Put, $"/api/staff/settings/staff/{Seed.Blerta}",
            StaffSettingsTests.Person(name: "Blerta", isActive: false, departmentIds: [Seed.Women], serviceIds: []));
        var inactive = await owner.SendJsonAsync(HttpMethod.Post, $"/api/staff/settings/staff/{Seed.Blerta}/invitation", new { email = "blerta@example.test" });
        await AssertProblemAsync(inactive, HttpStatusCode.Conflict, "staff.inactive");
    }

    [Fact]
    public async Task Garbage_links_show_the_invalid_page()
    {
        foreach (var path in new[] { "/sq/ftesa", "/sq/ftesa?token=abc", "/en/invite?token=" + new string('A', 43) })
        {
            var response = await Client.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }
}
