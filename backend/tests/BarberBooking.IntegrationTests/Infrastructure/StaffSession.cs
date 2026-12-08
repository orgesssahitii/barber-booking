using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>
/// A browser-like client for staff tests: HTTPS (the login cookie is Secure-only), keeps cookies, does not
/// follow redirects (so tests can check them), plus helpers to log in and get antiforgery tokens.
/// </summary>
public sealed partial class StaffSession(HttpClient client) : IDisposable
{
    public const string Password = "long-enough-password";

    public HttpClient Client { get; } = client;

    public static StaffSession Create(DatabaseFixture fixture) =>
        new(fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        }));

    /// <summary>Creates a login for a seeded staff member and links it (Staff.UserId). Returns the user id.</summary>
    public static async Task<int> CreateLoginAsync(DatabaseFixture fixture, int staffId, string email, string password = Password)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();

        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
        var created = await users.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(e => e.Description)));

        // Test setup across shops: no current shop here, so name the row directly.
        var staff = await db.Staff.IgnoreQueryFilters().SingleAsync(s => s.Id == staffId);
        staff.UserId = user.Id;
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>The hidden antiforgery field of the form on a page.</summary>
    public async Task<string> GetFormTokenAsync(string path)
    {
        var html = await Client.GetStringAsync(path);
        var match = FormTokenRegex().Match(html);
        Assert.True(match.Success, $"No antiforgery token on {path}");
        return match.Groups[1].Value;
    }

    public async Task<HttpResponseMessage> PostLoginAsync(string email, string password, bool rememberMe = false,
        string path = "/sq/hyrje", string? returnUrl = null, string? token = null)
    {
        token ??= await GetFormTokenAsync(path);
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = password
        };
        if (rememberMe) fields["RememberMe"] = "true";
        if (returnUrl is not null) fields["ReturnUrl"] = returnUrl;
        return await Client.PostAsync(path, new FormUrlEncodedContent(fields));
    }

    /// <summary>Logs in and checks it worked (redirect to the dashboard).</summary>
    public async Task LoginAsync(string email, string password = Password)
    {
        var response = await PostLoginAsync(email, password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/admin", response.Headers.Location?.OriginalString);
    }

    /// <summary>The request token the dashboard sends in X-XSRF-TOKEN.</summary>
    public async Task<string> GetApiTokenAsync()
    {
        var body = await Client.GetFromJsonAsync<JsonElement>("/api/staff/antiforgery");
        return body.GetProperty("token").GetString()!;
    }

    public void Dispose() => Client.Dispose();

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex FormTokenRegex();
}
