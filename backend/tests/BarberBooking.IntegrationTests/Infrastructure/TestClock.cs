namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>A clock the tests can set. Replaces TimeProvider.System inside the app under test.</summary>
public sealed class TestClock : TimeProvider
{
    /// <summary>Monday 7 June 2027, 08:00 in Prishtina (06:00 UTC). Every test starts from here.</summary>
    public static readonly DateTimeOffset DefaultNow = new(2027, 6, 7, 6, 0, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow { get; set; } = DefaultNow;

    public override DateTimeOffset GetUtcNow() => UtcNow;
}
