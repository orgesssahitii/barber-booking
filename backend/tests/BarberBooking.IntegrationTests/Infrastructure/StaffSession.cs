using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>
/// A browser-like client for staff tests: HTTPS (the login cookie is Secure-only), keeps cookies, does not
/// follow redirects (so tests can check them), plus helpers to log in and get antiforgery tokens.
/// </summary>
public sealed partial class StaffSession(HttpClient client, CookieContainer cookies, DatabaseFixture fixture) : IAsyncDisposable
{
    public const string Password = "long-enough-password";
    private static readonly Uri BaseAddress = new("https://localhost");

    private string? _apiToken;

    public HttpClient Client { get; } = client;

    /// <summary>Our own cookie jar (not the factory's hidden one), so a SignalR connection can share the login.</summary>
    public static StaffSession Create(DatabaseFixture fixture)
    {
        var cookies = new CookieContainer();
        var client = fixture.Factory.CreateDefaultClient(BaseAddress, new CookieContainerHandler(cookies));
        return new StaffSession(client, cookies, fixture);
    }

    /// <summary>A SignalR connection to the calendar hub with this session's login cookie (long polling over the test server).</summary>
    public HubConnection CreateHubConnection() =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(BaseAddress, "/hubs/calendar"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ =>
                    new CookieContainerHandler(cookies) { InnerHandler = fixture.Factory.Server.CreateHandler() };
            })
            .Build();

    /// <summary>JSON request with the antiforgery header, as the dashboard sends it.</summary>
    public async Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string url, object? body = null)
    {
        _apiToken ??= await GetApiTokenAsync();
        var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-XSRF-TOKEN", _apiToken);
        return await Client.SendAsync(request);
    }

    /// <summary>Multipart form (file uploads) with the antiforgery header, as the dashboard sends it.</summary>
    public async Task<HttpResponseMessage> SendFormAsync(string url, MultipartFormDataContent form)
    {
        _apiToken ??= await GetApiTokenAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        request.Headers.Add("X-XSRF-TOKEN", _apiToken);
        return await Client.SendAsync(request);
    }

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

    public ValueTask DisposeAsync()
    {
        Client.Dispose();
        return ValueTask.CompletedTask;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex FormTokenRegex();
}
