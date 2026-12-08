using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Auth;

/// <summary>Staff login/logout pages, the login cookie, lockout, and how the API answers without a login.</summary>
public partial class AuthenticationTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private const string OwnerEmail = "arben@example.test";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<int> CreateOwnerAsync() => StaffSession.CreateLoginAsync(Fixture, Seed.Arben, OwnerEmail);

    private static string Cookie(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal)) ?? ""
            : "";

    private static string ErrorText(string html) => ErrorRegex().Match(html).Groups[1].Value;

    [GeneratedRegex("<p class=\"auth-error\" role=\"alert\" id=\"login-error\">(.*?)</p>")]
    private static partial Regex ErrorRegex();

    [Theory]
    [InlineData("/sq/hyrje", "Hyni", "/en/login")]
    [InlineData("/en/login", "Log in", "/sq/hyrje")]
    public async Task Login_page_renders_in_both_languages_and_is_not_indexed(string path, string heading, string otherLanguage)
    {
        await using var session = StaffSession.Create(Fixture);
        var response = await session.Client.GetAsync(path, Ct);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"<h1>{heading}</h1>", html);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\" />", html);
        Assert.Contains("name=\"__RequestVerificationToken\"", html);
        Assert.Contains("autocomplete=\"current-password\"", html);
        Assert.Contains($"href=\"{otherLanguage}\"", html);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Correct_password_signs_in_with_a_secure_session_cookie_and_claims()
    {
        var userId = await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);

        var response = await session.PostLoginAsync(OwnerEmail, StaffSession.Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/admin", response.Headers.Location?.OriginalString);
        var cookie = Cookie(response, "__Host-bb.auth").ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.Contains("path=/", cookie);
        Assert.DoesNotContain("expires=", cookie);   // session cookie: gone when the browser closes

        var me = await session.Client.GetFromJsonAsync<JsonElement>("/api/staff/me", Ct);
        Assert.Equal(userId, me.GetProperty("userId").GetInt32());
        Assert.Equal("Arben", me.GetProperty("displayName").GetString());
        Assert.Equal("Owner", me.GetProperty("role").GetString());
        Assert.Equal(Seed.Arben, me.GetProperty("staffId").GetInt32());
        Assert.Equal(await QueryDbAsync(db => db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync(Ct)),
            me.GetProperty("shopId").GetInt32());

        var dashboard = await session.Client.GetStringAsync("/admin", Ct);
        Assert.Contains("id=\"admin-root\"", dashboard);
    }

    [Fact]
    public async Task Remember_me_makes_the_cookie_last_14_days()
    {
        await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);

        var response = await session.PostLoginAsync(OwnerEmail, StaffSession.Password, rememberMe: true);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var expires = Clock.UtcNow.AddDays(14).ToString("R");
        Assert.Contains($"expires={expires}", Cookie(response, "__Host-bb.auth"));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_generic_message()
    {
        await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);

        var wrongPassword = await session.PostLoginAsync(OwnerEmail, "not-the-password");
        var unknownEmail = await session.PostLoginAsync("nobody@example.test", "not-the-password");

        Assert.Equal(HttpStatusCode.OK, wrongPassword.StatusCode);
        var wrongPasswordHtml = WebUtility.HtmlDecode(await wrongPassword.Content.ReadAsStringAsync(Ct));
        var unknownEmailHtml = WebUtility.HtmlDecode(await unknownEmail.Content.ReadAsStringAsync(Ct));
        Assert.StartsWith("Email ose fjalëkalim i gabuar.", ErrorText(wrongPasswordHtml));
        Assert.Equal(ErrorText(wrongPasswordHtml), ErrorText(unknownEmailHtml));
        Assert.DoesNotContain("not-the-password", wrongPasswordHtml);   // the password is never echoed back
        Assert.Contains($"value=\"{OwnerEmail}\"", wrongPasswordHtml);  // the email is, to fix a typo
        Assert.Empty(Cookie(wrongPassword, "__Host-bb.auth"));
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_for_15_minutes()
    {
        var userId = await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);
        var token = await session.GetFormTokenAsync("/sq/hyrje");

        for (var i = 0; i < 5; i++)
            await session.PostLoginAsync(OwnerEmail, "not-the-password", token: token);

        // Now even the right password is refused, with the same message as before.
        var response = await session.PostLoginAsync(OwnerEmail, StaffSession.Password, token: token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("Email ose fjalëkalim i gabuar.", ErrorText(WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.Client.GetAsync("/api/staff/me", Ct)).StatusCode);

        // Identity's lockout uses the real clock, not the test clock.
        var lockoutEnd = await QueryDbAsync(db => db.Users.Where(u => u.Id == userId).Select(u => u.LockoutEnd).SingleAsync(Ct));
        Assert.NotNull(lockoutEnd);
        Assert.InRange(lockoutEnd.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task Inactive_staff_cannot_log_in()
    {
        await CreateOwnerAsync();
        await QueryDbAsync(db => db.Staff.Where(s => s.Id == Seed.Arben).ExecuteUpdateAsync(u => u.SetProperty(s => s.IsActive, false), Ct));
        await using var session = StaffSession.Create(Fixture);

        var response = await session.PostLoginAsync(OwnerEmail, StaffSession.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(Cookie(response, "__Host-bb.auth"));
    }

    [Fact]
    public async Task Login_without_the_form_token_is_rejected()
    {
        await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);

        var response = await session.Client.PostAsync("/sq/hyrje", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = OwnerEmail,
            ["Password"] = StaffSession.Password
        }), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(Cookie(response, "__Host-bb.auth"));
    }

    [Theory]
    [InlineData("/admin?view=week", "/admin?view=week")]
    [InlineData("https://evil.example/admin", "/admin")]
    [InlineData("//evil.example", "/admin")]
    public async Task Return_url_must_stay_on_this_site(string returnUrl, string expected)
    {
        await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);

        var response = await session.PostLoginAsync(OwnerEmail, StaffSession.Password, returnUrl: returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expected, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync(OwnerEmail);

        var page = await session.Client.GetStringAsync("/en/logout", Ct);
        Assert.Contains("You are logged in as Arben", page);
        var token = await session.GetFormTokenAsync("/en/logout");
        var response = await session.Client.PostAsync("/en/logout",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/en/login?loggedOut=true", response.Headers.Location?.OriginalString);
        Assert.Contains("You have logged out.", await session.Client.GetStringAsync("/en/login?loggedOut=true", Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.Client.GetAsync("/api/staff/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task Dashboard_page_redirects_to_the_login_page_when_logged_out()
    {
        await using var session = StaffSession.Create(Fixture);

        var response = await session.Client.GetAsync("/admin", Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sq/hyrje?returnUrl=%2Fadmin", response.Headers.Location?.PathAndQuery);
    }

    [Fact]
    public async Task Changes_by_a_logged_in_user_are_stamped_with_their_user_id()
    {
        var userId = await CreateOwnerAsync();
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync(OwnerEmail);

        var response = await session.Client.PostAsJsonAsync($"/api/public/{Seed.Slug}/appointments", new
        {
            serviceId = Seed.Haircut,
            staffId = Seed.Arben,
            startLocal = $"{Seed.Tuesday}T10:00",
            customerName = "Test Customer",
            customerPhone = "044 123 456"
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var appointment = await QueryDbAsync(db => db.Appointments.SingleAsync(Ct));
        Assert.Equal(userId.ToString(), appointment.CreatedBy);
        var audit = await QueryDbAsync(db => db.AuditLogs.Where(a => a.EntityName == "Appointment").SingleAsync(Ct));
        Assert.Equal(userId.ToString(), audit.UserId);
    }
}
