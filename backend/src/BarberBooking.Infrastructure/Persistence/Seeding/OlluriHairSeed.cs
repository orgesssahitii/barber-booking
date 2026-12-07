using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Infrastructure.Persistence.Seeding;

/// <summary>
/// Development seed for the first shop, Olluri Hair. Staff names, prices and hours are PLACEHOLDERS
/// to be replaced with the shop's real data. Idempotent: does nothing if the shop already exists.
/// Hooked into EF Core's UseSeeding/UseAsyncSeeding, so it runs on "dotnet ef database update" and Migrate().
/// </summary>
public static class OlluriHairSeed
{
    public const string Slug = "olluri-hair";

    public static void Seed(DbContext context)
    {
        if (context.Set<Shop>().Any(s => s.Slug == Slug)) return;

        context.Set<Shop>().Add(BuildShop());
        context.SaveChanges();
    }

    public static async Task SeedAsync(DbContext context, CancellationToken cancellationToken)
    {
        if (await context.Set<Shop>().AnyAsync(s => s.Slug == Slug, cancellationToken)) return;

        context.Set<Shop>().Add(BuildShop());
        await context.SaveChangesAsync(cancellationToken);
    }

    // Builds the whole object graph in memory; EF inserts it in one SaveChanges, in the right order,
    // and fills in all the foreign keys and join-table rows from the navigations.
    private static Shop BuildShop()
    {
        var shop = new Shop
        {
            Name = "Olluri Hair",
            Slug = Slug,
            TimeZone = "Europe/Belgrade",
            SlotIntervalMinutes = 15,
            Phone = "+383 44 000 000",                 // placeholder
            Address = "Prishtinë, Kosovë",            // placeholder
            Latitude = 42.6629,
            Longitude = 21.1655,
            DescriptionSq = "Sallon flokësh për meshkuj dhe femra në Prishtinë.",
            DescriptionEn = "Hair salon for men and women in Prishtina."
        };

        // --- Opening hours: Mon–Fri 09:00–20:00, Sat 09:00–18:00, Sunday closed (no row) ---
        foreach (var day in Weekdays)
            shop.OpeningHours.Add(new OpeningHours { DayOfWeek = day, OpenTime = T(9), CloseTime = T(20) });
        shop.OpeningHours.Add(new OpeningHours { DayOfWeek = DayOfWeek.Saturday, OpenTime = T(9), CloseTime = T(18) });

        // --- Departments ---
        var men = new Department { Name = "Meshkuj", NameEn = "Men", SortOrder = 1 };
        var women = new Department { Name = "Femra", NameEn = "Women", SortOrder = 2 };
        shop.Departments.Add(men);
        shop.Departments.Add(women);

        // --- Services (Albanian + English names; prices in EUR) ---
        var haircut      = Svc(men, "Qethje", "Haircut", 30, 5, 8m);
        var beard        = Svc(men, "Rregullim i mjekrës", "Beard trim", 15, 0, 4m);
        var haircutBeard = Svc(men, "Qethje + mjekër", "Haircut + beard", 45, 5, 11m);
        var kidsCut      = Svc(men, "Qethje për fëmijë", "Kids' haircut", 20, 5, 5m);
        var shave        = Svc(men, "Rruajtje me peshqir të nxehtë", "Hot towel shave", 30, 5, 6m);

        var blowDry      = Svc(women, "Fën", "Blow-dry", 30, 5, 10m);
        var womenCut     = Svc(women, "Qethje për femra", "Women's haircut", 45, 5, 15m);
        var colour       = Svc(women, "Ngjyrosje", "Colouring", 90, 10, 35m);
        var balayage     = Svc(women, "Balayage", "Balayage", 150, 15, 60m);
        var updo         = Svc(women, "Model flokësh për raste", "Occasion updo", 60, 5, 25m);

        Service[] menServices = [haircut, beard, haircutBeard, kidsCut, shave];
        Service[] womenServices = [blowDry, womenCut, colour, balayage, updo];

        // --- Staff (placeholder names) ---
        // Owner who also cuts; split shift on weekdays (lunch break 13:00–14:00).
        var arben = Person(shop, "Arben", StaffRole.Owner, "#2563EB", men, menServices);
        AddWeekdayShift(arben, 9, 13);
        AddWeekdayShift(arben, 14, 18);
        AddShift(arben, DayOfWeek.Saturday, 9, 16);

        // Late shift barber; does not do hot towel shaves.
        var driton = Person(shop, "Driton", StaffRole.Staff, "#16A34A", men, [haircut, beard, haircutBeard, kidsCut]);
        AddWeekdayShift(driton, 12, 20);
        AddShift(driton, DayOfWeek.Saturday, 10, 18);

        var elira = Person(shop, "Elira", StaffRole.Staff, "#DB2777", women, womenServices);
        AddWeekdayShift(elira, 9, 17);
        AddShift(elira, DayOfWeek.Saturday, 9, 17);

        // Does everything except balayage.
        var blerta = Person(shop, "Blerta", StaffRole.Staff, "#9333EA", women, [blowDry, womenCut, colour, updo]);
        AddWeekdayShift(blerta, 12, 20);
        AddShift(blerta, DayOfWeek.Saturday, 10, 18);

        // Reception: takes bookings, offers no services, so never appears in the booking flow.
        Person(shop, "Vjosa", StaffRole.Reception, "#EA580C", department: null, services: []);

        return shop;
    }

    private static readonly DayOfWeek[] Weekdays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static TimeOnly T(int hour) => new(hour, 0);

    private static Service Svc(Department department, string name, string nameEn, int minutes, int buffer, decimal price)
    {
        var service = new Service
        {
            Name = name, NameEn = nameEn, DurationMinutes = minutes, BufferAfterMinutes = buffer, Price = price
        };
        department.Services.Add(service);
        return service;
    }

    private static Staff Person(Shop shop, string name, StaffRole role, string color,
        Department? department, IEnumerable<Service> services)
    {
        var staff = new Staff { DisplayName = name, Role = role, Color = color };
        if (department is not null) staff.Departments.Add(department);
        foreach (var service in services) staff.Services.Add(service);
        shop.Staff.Add(staff);
        return staff;
    }

    private static void AddWeekdayShift(Staff staff, int fromHour, int toHour)
    {
        foreach (var day in Weekdays) AddShift(staff, day, fromHour, toHour);
    }

    private static void AddShift(Staff staff, DayOfWeek day, int fromHour, int toHour) =>
        staff.WorkingHours.Add(new WorkingHours { DayOfWeek = day, StartTime = T(fromHour), EndTime = T(toHour) });
}
