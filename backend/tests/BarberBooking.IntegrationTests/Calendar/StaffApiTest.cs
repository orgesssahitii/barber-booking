using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Infrastructure;

namespace BarberBooking.IntegrationTests.Calendar;

/// <summary>
/// Base for the staff API tests: log in as a seeded staff member, send JSON with the antiforgery header,
/// read ProblemDetails. Test day: Tuesday 8 June 2027 (UTC+2); clock: Monday 7 June 08:00 local.
/// </summary>
public abstract class StaffApiTest(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Creates a login for the staff member and signs in with it.</summary>
    protected async Task<StaffSession> LoginAsync(int staffId)
    {
        var email = $"staff{staffId}@example.test";
        await StaffSession.CreateLoginAsync(Fixture, staffId, email);
        var session = StaffSession.Create(Fixture);
        await session.LoginAsync(email);
        return session;
    }

    protected static Task<HttpResponseMessage> QuickAddAsync(StaffSession session, int staffId, string time,
        string? phone = "044 555 111", string? name = "Test Customer", int serviceId = Seed.Haircut,
        string source = "Phone", bool overrideWarnings = false, string day = Seed.Tuesday) =>
        session.SendJsonAsync(HttpMethod.Post, "/api/staff/appointments", new
        {
            customerPhone = phone,
            customerName = name,
            serviceId,
            staffId,
            startLocal = $"{day}T{time}",
            source,
            overrideWarnings
        });

    /// <summary>The appointment as the dashboard sees it (incl. the rowVersion to send back).</summary>
    protected static async Task<JsonElement> GetAppointmentAsync(StaffSession session, int id)
    {
        var response = await session.Client.GetAsync($"/api/staff/appointments/{id}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonAsync(response);
    }

    protected static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    /// <summary>Asserts the status and the ProblemDetails code, and returns the body.</summary>
    protected static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await JsonAsync(response);
        Assert.True(status == response.StatusCode, $"Expected {status}, got {response.StatusCode}: {body}");
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    protected static string[] Strings(JsonElement array) =>
        array.EnumerateArray().Select(e => e.GetString()!).ToArray();

    /// <summary>Sets the test clock to a local time in June 2027 (UTC+2).</summary>
    protected void SetLocalNow(int day, int hour, int minute = 0) =>
        Clock.UtcNow = new DateTimeOffset(2027, 6, day, hour, minute, 0, TimeSpan.FromHours(2));
}
