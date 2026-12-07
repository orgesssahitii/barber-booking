using BarberBooking.IntegrationTests.Infrastructure;

// One app + database for the whole run. Tests share that database, so parallel runs are
// switched off in xunit.runner.json.
[assembly: AssemblyFixture(typeof(DatabaseFixture))]
