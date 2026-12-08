using BarberBooking.Application.Common;
using BarberBooking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

    /// <summary>
    /// Runs a query against the test database through the app's own DbContext, working in the seeded shop
    /// (or <paramref name="shopId"/>): tenant-filtered sets only show that shop's rows, as in the app.
    /// </summary>
    protected async Task<T> QueryDbAsync<T>(Func<BarberBookingDbContext, Task<T>> query, int? shopId = null)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();
        scope.ServiceProvider.GetRequiredService<ICurrentShop>().Use(shopId ?? await SeedShopIdAsync(db));
        return await query(db);
    }

    private static Task<int> SeedShopIdAsync(BarberBookingDbContext db) =>
        db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync();
}
