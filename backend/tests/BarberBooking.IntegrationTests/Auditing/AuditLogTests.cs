using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Auditing;

public class AuditLogTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(int Id, string Token)> BookAsync()
    {
        var response = await Client.PostAsJsonAsync($"/api/public/{Seed.Slug}/appointments", new
        {
            serviceId = Seed.Haircut,
            staffId = Seed.Arben,
            startLocal = $"{Seed.Tuesday}T10:00",
            customerName = "Besnik Krasniqi",
            customerPhone = "044 123 456"
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (body.GetProperty("appointmentId").GetInt32(), body.GetProperty("manageToken").GetString()!);
    }

    [Fact]
    public async Task Booking_writes_audit_rows_for_the_appointment_and_the_new_customer()
    {
        var (id, token) = await BookAsync();

        var logs = await QueryDbAsync(db => db.AuditLogs
            .Where(a => a.EntityName == "Appointment" || a.EntityName == "Customer")
            .ToListAsync(Ct));
        var shopId = await QueryDbAsync(db => db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync(Ct));

        var appointment = Assert.Single(logs, l => l.EntityName == "Appointment");
        Assert.Equal(AuditAction.Added, appointment.Action);
        Assert.Equal(id.ToString(), appointment.EntityId);
        Assert.Equal(shopId, appointment.ShopId);
        Assert.Null(appointment.UserId);              // public booking: no logged-in user
        Assert.Null(appointment.OldValues);
        Assert.Contains("\"Status\":\"Booked\"", appointment.NewValues);
        Assert.Contains("\"Source\":\"Online\"", appointment.NewValues);
        Assert.DoesNotContain(token, appointment.NewValues);   // the manage link stays secret
        Assert.Equal(TestClock.DefaultNow.UtcDateTime, appointment.TimestampUtc);

        var customer = Assert.Single(logs, l => l.EntityName == "Customer");
        Assert.Equal(AuditAction.Added, customer.Action);
        Assert.Contains("\"Phone\":\"+38344123456\"", customer.NewValues);

        var createdBy = await QueryDbAsync(db => db.Appointments.Where(a => a.Id == id).Select(a => a.CreatedBy).SingleAsync(Ct));
        Assert.Null(createdBy);
    }

    [Fact]
    public async Task Cancel_records_only_the_status_change()
    {
        var (id, token) = await BookAsync();
        Clock.UtcNow = TestClock.DefaultNow.AddMinutes(30);

        var response = await Client.PostAsync($"/api/public/appointments/{token}/cancel", null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var log = await QueryDbAsync(db => db.AuditLogs
            .SingleAsync(a => a.EntityName == "Appointment" && a.Action == AuditAction.Modified, Ct));
        Assert.Equal(id.ToString(), log.EntityId);
        Assert.Equal("{\"Status\":\"Booked\"}", log.OldValues);
        Assert.Equal("{\"Status\":\"Cancelled\"}", log.NewValues);
        Assert.Equal(Clock.UtcNow.UtcDateTime, log.TimestampUtc);

        var updatedUtc = await QueryDbAsync(db => db.Appointments.Where(a => a.Id == id).Select(a => a.UpdatedUtc).SingleAsync(Ct));
        Assert.Equal(Clock.UtcNow.UtcDateTime, updatedUtc);
    }

    [Fact]
    public async Task Cancelling_twice_adds_no_second_audit_row()
    {
        var (_, token) = await BookAsync();

        await Client.PostAsync($"/api/public/appointments/{token}/cancel", null, Ct);
        await Client.PostAsync($"/api/public/appointments/{token}/cancel", null, Ct);

        var modified = await QueryDbAsync(db => db.AuditLogs.CountAsync(a => a.EntityName == "Appointment" && a.Action == AuditAction.Modified, Ct));
        Assert.Equal(1, modified);
    }

    [Fact]
    public async Task Seeding_is_audited_with_the_shop_of_each_row()
    {
        // Services and working hours have no ShopId column; the shop comes from their department / staff member.
        var shopIds = await QueryDbAsync(db => db.AuditLogs
            .Where(a => a.EntityName == "Service" || a.EntityName == "WorkingHours")
            .Select(a => a.ShopId).Distinct().ToListAsync(Ct));
        var shopId = await QueryDbAsync(db => db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync(Ct));

        Assert.Equal([shopId], shopIds);
    }
}
