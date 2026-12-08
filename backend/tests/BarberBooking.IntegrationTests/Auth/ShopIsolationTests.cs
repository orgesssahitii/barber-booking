using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.Application.Common;
using BarberBooking.Infrastructure.Persistence;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Auth;

/// <summary>Two shops in one database: each sees only its own rows, through the API and in the DbContext itself.</summary>
public class ShopIsolationTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private const string OtherOwnerEmail = "besnik@example.test";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Row counts of every tenant-owned set, as the DbContext shows them for the given shop (null = none).</summary>
    private async Task<Dictionary<string, int>> VisibleCountsAsync(int? shopId)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();
        if (shopId is { } id)
            scope.ServiceProvider.GetRequiredService<ICurrentShop>().Use(id);

        return new Dictionary<string, int>
        {
            ["Departments"] = await db.Departments.CountAsync(Ct),
            ["OpeningHours"] = await db.OpeningHours.CountAsync(Ct),
            ["Staff"] = await db.Staff.CountAsync(Ct),
            ["WorkingHours"] = await db.WorkingHours.CountAsync(Ct),
            ["TimeOffs"] = await db.TimeOffs.CountAsync(Ct),
            ["Services"] = await db.Services.CountAsync(Ct),
            ["Customers"] = await db.Customers.CountAsync(Ct),
            ["Appointments"] = await db.Appointments.CountAsync(Ct),
            ["GalleryImages"] = await db.GalleryImages.CountAsync(Ct),
            ["AuditLogs"] = await db.AuditLogs.CountAsync(Ct)
        };
    }

    /// <summary>The same counts, worked out by hand with IgnoreQueryFilters + an explicit shop condition.</summary>
    private async Task<Dictionary<string, int>> ActualCountsAsync(int shopId)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();

        return new Dictionary<string, int>
        {
            ["Departments"] = await db.Departments.IgnoreQueryFilters().CountAsync(d => d.ShopId == shopId, Ct),
            ["OpeningHours"] = await db.OpeningHours.IgnoreQueryFilters().CountAsync(o => o.ShopId == shopId, Ct),
            ["Staff"] = await db.Staff.IgnoreQueryFilters().CountAsync(s => s.ShopId == shopId, Ct),
            ["WorkingHours"] = await db.WorkingHours.IgnoreQueryFilters().CountAsync(w => w.Staff.ShopId == shopId, Ct),
            ["TimeOffs"] = await db.TimeOffs.IgnoreQueryFilters().CountAsync(t => t.Staff.ShopId == shopId, Ct),
            ["Services"] = await db.Services.IgnoreQueryFilters().CountAsync(s => s.Department.ShopId == shopId, Ct),
            ["Customers"] = await db.Customers.IgnoreQueryFilters().CountAsync(c => c.ShopId == shopId, Ct),
            ["Appointments"] = await db.Appointments.IgnoreQueryFilters().CountAsync(a => a.ShopId == shopId, Ct),
            ["GalleryImages"] = await db.GalleryImages.IgnoreQueryFilters().CountAsync(g => g.ShopId == shopId, Ct),
            ["AuditLogs"] = await db.AuditLogs.IgnoreQueryFilters().CountAsync(a => a.ShopId == shopId, Ct)
        };
    }

    private async Task<int> SeedShopIdAsync() =>
        await QueryDbAsync(db => db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync(Ct));

    [Fact]
    public async Task Every_tenant_owned_set_shows_only_the_current_shops_rows()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, 8, "+38344100100");
        await QueryDbAsync(db =>
        {
            db.TimeOffs.Add(new() { StaffId = Seed.Driton, StartUtc = new(2027, 6, 10, 7, 0, 0, DateTimeKind.Utc), EndUtc = new(2027, 6, 10, 18, 0, 0, DateTimeKind.Utc) });
            return db.SaveChangesAsync(Ct);
        });
        var seedShopId = await SeedShopIdAsync();

        foreach (var shopId in new[] { seedShopId, other.ShopId })
        {
            var actual = await ActualCountsAsync(shopId);
            Assert.All(actual, count => Assert.True(count.Value > 0, $"{count.Key}: the test needs rows in every set"));
            Assert.Equal(actual, await VisibleCountsAsync(shopId));
        }
    }

    [Fact]
    public async Task Without_a_current_shop_no_tenant_rows_are_visible()
    {
        await TestData.AddSecondShopAsync(Fixture);

        var visible = await VisibleCountsAsync(shopId: null);

        Assert.All(visible, count => Assert.Equal(0, count.Value));   // fail closed: never "all shops"
    }

    [Fact]
    public async Task Staff_of_one_shop_cannot_read_another_shops_appointment()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        var seedAppointment = await TestData.AddSeedAppointmentAsync(Fixture, Seed.Arben, 8, "+38344100100");
        await StaffSession.CreateLoginAsync(Fixture, other.OwnerStaffId, OtherOwnerEmail);
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync(OtherOwnerEmail);

        var foreign = await session.Client.GetAsync($"/api/staff/appointments/{seedAppointment}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);   // as if it did not exist

        var own = await session.Client.GetFromJsonAsync<JsonElement>($"/api/staff/appointments/{other.AppointmentId}", Ct);
        Assert.Equal("Other Customer", own.GetProperty("customerName").GetString());
        Assert.Equal("2027-06-08T10:00:00+02:00", own.GetProperty("startLocal").GetString());
    }

    [Fact]
    public async Task Changing_settings_only_touches_the_users_own_shop()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        var otherUserId = await StaffSession.CreateLoginAsync(Fixture, other.OwnerStaffId, OtherOwnerEmail);
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync(OtherOwnerEmail);

        var request = new HttpRequestMessage(HttpMethod.Put, "/api/staff/settings")
        {
            Content = JsonContent.Create(new { slotIntervalMinutes = 30, cancellationCutoffHours = 24 })
        };
        request.Headers.Add("X-XSRF-TOKEN", await session.GetApiTokenAsync());
        var response = await session.Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var settings = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(TestData.SecondSlug, settings.GetProperty("slug").GetString());
        var shops = await QueryDbAsync(db => db.Shops.OrderBy(s => s.Id)
            .Select(s => new { s.Slug, s.SlotIntervalMinutes, s.CancellationCutoffHours }).ToListAsync(Ct));
        Assert.Equal(new { Slug = Seed.Slug, SlotIntervalMinutes = 15, CancellationCutoffHours = 2 }, shops[0]);
        Assert.Equal(new { Slug = TestData.SecondSlug, SlotIntervalMinutes = 30, CancellationCutoffHours = 24 }, shops[1]);

        // Audited in the right shop, with the user.
        var audit = await QueryDbAsync(db => db.AuditLogs.SingleAsync(a => a.EntityName == "Shop" && a.Action == Domain.Enums.AuditAction.Modified, Ct), other.ShopId);
        Assert.Equal(other.ShopId, audit.ShopId);
        Assert.Equal(otherUserId.ToString(), audit.UserId);
        Assert.Contains("\"SlotIntervalMinutes\":30", audit.NewValues);
    }

    [Fact]
    public async Task Public_pages_show_the_shop_named_in_the_url_even_to_a_logged_in_user_of_another_shop()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        await StaffSession.CreateLoginAsync(Fixture, Seed.Arben, "arben@example.test");
        await using var session = StaffSession.Create(Fixture);
        await session.LoginAsync("arben@example.test");   // logged in to Olluri Hair

        var shop = await session.Client.GetFromJsonAsync<JsonElement>($"/api/public/{other.Slug}", Ct);

        var department = Assert.Single(shop.GetProperty("departments").EnumerateArray());
        Assert.Equal("Berber", department.GetProperty("name").GetString());
        Assert.Equal(other.ServiceId, Assert.Single(department.GetProperty("services").EnumerateArray()).GetProperty("id").GetInt32());

        var seeded = await Client.GetFromJsonAsync<JsonElement>($"/api/public/{Seed.Slug}", Ct);
        Assert.Equal(2, seeded.GetProperty("departments").GetArrayLength());
        Assert.DoesNotContain(seeded.GetProperty("departments").EnumerateArray(), d => d.GetProperty("name").GetString() == "Berber");
    }

    [Fact]
    public async Task A_manage_link_finds_its_booking_in_whichever_shop_it_belongs_to()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);

        var booking = await Client.GetFromJsonAsync<JsonElement>($"/api/public/appointments/{other.ManageToken}", Ct);

        Assert.Equal(TestData.SecondSlug, booking.GetProperty("shopSlug").GetString());
        Assert.Equal("Other Customer", booking.GetProperty("customerName").GetString());
    }
}
