using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using BarberBooking.Infrastructure.Email;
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
    protected FakeEmailSender Emails => Fixture.Emails;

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

    /// <summary>What the background sender does every few seconds: one round of the outbox processor.</summary>
    protected async Task<int> ProcessEmailsAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>().ProcessDueAsync();
    }

    /// <summary>Every outbox row, all shops (the outbox processor's view).</summary>
    protected async Task<List<EmailMessage>> OutboxAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();
        return await db.EmailMessages.IgnoreQueryFilters([TenantFilter.Name]).AsNoTracking().OrderBy(m => m.Id).ToListAsync();
    }

    private static Task<int> SeedShopIdAsync(BarberBookingDbContext db) =>
        db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync();
}
