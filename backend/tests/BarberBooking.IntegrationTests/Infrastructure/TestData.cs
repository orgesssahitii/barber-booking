using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Infrastructure;

/// <summary>Ids of the second shop created by <see cref="TestData.AddSecondShopAsync"/>.</summary>
public sealed record SecondShop(int ShopId, string Slug, int OwnerStaffId, int ServiceId, int AppointmentId, string ManageToken);

/// <summary>
/// Extra rows for tests, written straight to the database (no current shop needed for inserts; reads use
/// IgnoreQueryFilters because test setup works across shops).
/// </summary>
public static class TestData
{
    public const string SecondSlug = "other-salon";

    /// <summary>A second, complete shop: one row in every tenant-owned table, so isolation can be checked everywhere.</summary>
    public static async Task<SecondShop> AddSecondShopAsync(DatabaseFixture fixture)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();

        var shop = new Shop { Name = "Other Salon", Slug = SecondSlug, TimeZone = "Europe/Belgrade" };
        var department = new Department { Shop = shop, Name = "Berber", NameEn = "Barber", SortOrder = 1 };
        var service = new Service { Department = department, Name = "Qethje", NameEn = "Cut", DurationMinutes = 30, Price = 10m };
        var owner = new Staff { Shop = shop, DisplayName = "Besnik", Role = StaffRole.Owner, Color = "#111111" };
        owner.Departments.Add(department);
        owner.Services.Add(service);
        owner.WorkingHours.Add(new WorkingHours { DayOfWeek = DayOfWeek.Tuesday, StartTime = new(9, 0), EndTime = new(17, 0) });
        owner.TimeOffs.Add(new TimeOff { StartUtc = new(2027, 6, 9, 7, 0, 0, DateTimeKind.Utc), EndUtc = new(2027, 6, 9, 15, 0, 0, DateTimeKind.Utc), Reason = "Dentist" });
        var customer = new Customer { Shop = shop, Name = "Other Customer", Phone = "+38344999888" };
        var appointment = new Appointment
        {
            Shop = shop, Staff = owner, Customer = customer, Service = service,
            StartUtc = new(2027, 6, 8, 8, 0, 0, DateTimeKind.Utc), EndUtc = new(2027, 6, 8, 8, 30, 0, DateTimeKind.Utc),
            Source = BookingSource.Phone, PriceAtBooking = 10m, ManageToken = "other-salon-token-aaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            CreatedUtc = new(2027, 6, 1, 8, 0, 0, DateTimeKind.Utc)
        };
        db.AddRange(shop, department, service, owner, customer, appointment,
            new OpeningHours { Shop = shop, DayOfWeek = DayOfWeek.Tuesday, OpenTime = new(9, 0), CloseTime = new(17, 0) },
            new GalleryImage { Shop = shop, Url = "/images/other.jpg", Caption = "Other", SortOrder = 1 });
        await db.SaveChangesAsync();

        return new SecondShop(shop.Id, shop.Slug, owner.Id, service.Id, appointment.Id, appointment.ManageToken);
    }

    /// <summary>A booked appointment in the seeded shop for a staff member on the Tuesday test day. Returns its id.</summary>
    public static async Task<int> AddSeedAppointmentAsync(DatabaseFixture fixture, int staffId, int hourUtc, string customerPhone)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();
        var shopId = await db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync();

        var appointment = new Appointment
        {
            ShopId = shopId, StaffId = staffId, ServiceId = Seed.Haircut,
            Customer = new Customer { ShopId = shopId, Name = "Seed Customer " + customerPhone, Phone = customerPhone },
            StartUtc = new(2027, 6, 8, hourUtc, 0, 0, DateTimeKind.Utc), EndUtc = new(2027, 6, 8, hourUtc, 30, 0, DateTimeKind.Utc),
            Source = BookingSource.Phone, PriceAtBooking = 8m, ManageToken = Guid.NewGuid().ToString("N"),
            CreatedUtc = new(2027, 6, 1, 8, 0, 0, DateTimeKind.Utc)
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment.Id;
    }
}
