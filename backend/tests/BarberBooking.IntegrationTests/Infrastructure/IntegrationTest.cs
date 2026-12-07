using BarberBooking.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>Base class: every test starts with a freshly seeded database and the default clock.</summary>
public abstract class IntegrationTest(DatabaseFixture fixture) : IAsyncLifetime
{
    protected DatabaseFixture Fixture { get; } = fixture;
    protected HttpClient Client { get; } = fixture.Factory.CreateClient();
    protected TestClock Clock => Fixture.Clock;

    public async ValueTask InitializeAsync() => await Fixture.ResetAsync();

    public ValueTask DisposeAsync()
    {
        Client.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Runs a query against the test database through the app's own DbContext.</summary>
    protected async Task<T> QueryDbAsync<T>(Func<BarberBookingDbContext, Task<T>> query)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>());
    }
}
