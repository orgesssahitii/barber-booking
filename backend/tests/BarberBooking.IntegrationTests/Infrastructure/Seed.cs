namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>Ids of the seed data. Stable because the reset reseeds identity columns (see PublicApiTests).</summary>
public static class Seed
{
    public const string Slug = "olluri-hair";

    public const int Men = 1;         // departments
    public const int Women = 2;

    public const int Haircut = 1;     // 30 min + 5 buffer, 8 EUR, Arben + Driton
    public const int Colouring = 8;   // 90 min + 10 buffer, Elira + Blerta

    public const int Arben = 1;       // Tue: 09–13 and 14–18 (role Owner)
    public const int Driton = 2;      // Tue: 12–20 (role Staff)
    public const int Elira = 3;       // women (role Staff)
    public const int Blerta = 4;      // women (role Staff)
    public const int Vjosa = 5;       // role Reception

    /// <summary>Tuesday after the test clock's Monday: a normal working day.</summary>
    public const string Tuesday = "2027-06-08";
}
