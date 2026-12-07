namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>Ids of the seed data. Stable because the reset reseeds identity columns (see PublicApiTests).</summary>
public static class Seed
{
    public const string Slug = "olluri-hair";

    public const int Haircut = 1;     // 30 min + 5 buffer, 8 EUR, Arben + Driton
    public const int Colouring = 8;   // 90 min + 10 buffer, Elira + Blerta

    public const int Arben = 1;       // Tue: 09–13 and 14–18
    public const int Driton = 2;      // Tue: 12–20

    /// <summary>Tuesday after the test clock's Monday: a normal working day.</summary>
    public const string Tuesday = "2027-06-08";
}
