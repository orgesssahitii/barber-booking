using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Api;

public class AbuseProtectionTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Exceeding_the_rate_limit_returns_429_problem_details()
    {
        // A second app instance with a small limit (the shared one allows plenty for the other tests).
        await using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:PublicWrites:PermitLimit", "3"));
        using var client = factory.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
            statuses.Add((await client.PostAsync("/api/public/appointments/no-such-token/cancel", null, Ct)).StatusCode);

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], statuses);

        var limited = await client.PostAsync("/api/public/appointments/no-such-token/cancel", null, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.True(limited.Headers.Contains("Retry-After"));
        var problem = await limited.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(429, problem.GetProperty("status").GetInt32());
        Assert.Equal("rate_limit.exceeded", problem.GetProperty("code").GetString());

        // Reading is not limited.
        var read = await client.GetAsync($"/api/public/{Seed.Slug}", Ct);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task Filled_honeypot_looks_accepted_but_books_nothing()
    {
        var response = await Client.PostAsJsonAsync($"/api/public/{Seed.Slug}/appointments", new
        {
            serviceId = Seed.Haircut,
            staffId = Seed.Arben,
            startLocal = $"{Seed.Tuesday}T10:00",
            customerName = "Spam Bot",
            customerPhone = "044 123 456",
            website = "https://spam.example"
        }, Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(0, await QueryDbAsync(db => db.Appointments.CountAsync(Ct)));
        Assert.Equal(0, await QueryDbAsync(db => db.Customers.CountAsync(Ct)));
    }
}
