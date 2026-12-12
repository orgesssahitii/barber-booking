using BarberBooking.Infrastructure.Persistence;
using BarberBooking.Infrastructure.Persistence.Seeding;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Respawn;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>
/// One per test run (assembly fixture): starts the app, creates/migrates the test database once,
/// and resets it to the seed data before every test.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    public const string DatabaseName = "BarberBooking_Tests";

    // Override with the BARBERBOOKING_TEST_DB environment variable if another server is needed.
    public static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("BARBERBOOKING_TEST_DB")
        ?? $"Server=localhost;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True";

    private Respawner _respawner = null!;

    public TestClock Clock { get; } = new();
    public FakeEmailSender Emails { get; } = new();
    public BarberBookingApiFactory Factory { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Factory = new BarberBookingApiFactory(ConnectionString, Clock, Emails);

        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();

        // Safety net: the reset below deletes every row, so never run against anything but the test database.
        var database = db.Database.GetDbConnection().Database;
        if (database != DatabaseName)
            throw new InvalidOperationException($"Integration tests must use '{DatabaseName}', but the app is configured for '{database}'.");

        // Creates the database if needed and applies all migrations (the seeder also runs here).
        await db.Database.MigrateAsync();

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = ["__EFMigrationsHistory"],
            WithReseed = true   // identity values restart, so seeded rows get the same Ids in every test
        });
    }

    /// <summary>Empties every table, puts the seed data back and resets the clock and the fake mail server.</summary>
    public async Task ResetAsync()
    {
        await using (var connection = new SqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await _respawner.ResetAsync(connection);
        }

        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();
        await OlluriHairSeed.SeedAsync(db, CancellationToken.None);

        Clock.UtcNow = TestClock.DefaultNow;
        Emails.Reset();

        // Uploaded files belong to the reset database: start every test with an empty media folder.
        if (Directory.Exists(Factory.MediaRoot))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(Factory.MediaRoot))
            {
                if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true);
                else File.Delete(entry);
            }
        }
    }

    public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
}
