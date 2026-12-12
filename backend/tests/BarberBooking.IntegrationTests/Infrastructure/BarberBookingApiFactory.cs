using BarberBooking.Application.Common.Emails;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>
/// Runs the real Web app in memory, pointed at the test database, a settable clock and a fake mail server.
/// The background email sender is off: tests run the outbox processor themselves, when they choose.
/// </summary>
public sealed class BarberBookingApiFactory(string connectionString, TestClock clock, FakeEmailSender emails) : WebApplicationFactory<Program>
{
    /// <summary>Uploaded files of this test run: a temporary folder, removed when the factory is disposed.</summary>
    public string MediaRoot { get; } = Path.Combine(Path.GetTempPath(), "barberbooking-tests", "media-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:BarberBooking", connectionString);
        // Most tests send many requests from one (empty) address; AbuseProtectionTests lowers it again.
        builder.UseSetting("RateLimiting:PublicWrites:PermitLimit", "100000");
        builder.UseSetting("Email:SendingEnabled", "false");
        builder.UseSetting("Email:BaseUrl", "https://localhost");
        builder.UseSetting("Media:RootPath", MediaRoot);
        builder.UseSetting("RateLimiting:Uploads:PermitLimit", "100000");
        builder.UseSetting("Media:CleanupUnusedImages", "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(emails);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteMedia();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            DeleteMedia();
    }

    private void DeleteMedia()
    {
        if (Directory.Exists(MediaRoot))
            Directory.Delete(MediaRoot, recursive: true);
    }
}
