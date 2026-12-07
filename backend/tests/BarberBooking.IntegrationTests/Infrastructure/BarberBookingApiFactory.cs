using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>Runs the real Web app in memory, pointed at the test database and a settable clock.</summary>
public sealed class BarberBookingApiFactory(string connectionString, TestClock clock) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:BarberBooking", connectionString);
        // Most tests send many requests from one (empty) address; AbuseProtectionTests lowers it again.
        builder.UseSetting("RateLimiting:PublicWrites:PermitLimit", "100000");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        });
    }
}
