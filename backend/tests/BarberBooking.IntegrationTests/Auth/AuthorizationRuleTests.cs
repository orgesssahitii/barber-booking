using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using BarberBooking.Application.Common;
using BarberBooking.IntegrationTests.Infrastructure;
using BarberBooking.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Auth;

/// <summary>Named policies and the resource-based appointment rule (Staff: own calendar only).</summary>
public class AuthorizationRuleTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<StaffSession> LoginAsync(int staffId, string email)
    {
        await StaffSession.CreateLoginAsync(Fixture, staffId, email);
        var session = StaffSession.Create(Fixture);
        await session.LoginAsync(email);
        return session;
    }

    private static async Task<HttpResponseMessage> PutSettingsAsync(StaffSession session, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/staff/settings") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-XSRF-TOKEN", await session.GetApiTokenAsync());
        return await session.Client.SendAsync(request, Ct);
    }

    [Theory]
    [InlineData(Seed.Vjosa)]    // Reception
    [InlineData(Seed.Driton)]   // Staff
    public async Task Only_the_owner_may_change_settings(int staffId)
    {
        await using var session = await LoginAsync(staffId, "someone@example.test");

        var response = await PutSettingsAsync(session, new { slotIntervalMinutes = 30, cancellationCutoffHours = 24 });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(15, await QueryDbAsync(db => db.Shops.Select(s => s.SlotIntervalMinutes).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Settings_are_validated()
    {
        await using var session = await LoginAsync(Seed.Arben, "arben@example.test");

        var response = await PutSettingsAsync(session, new { slotIntervalMinutes = 7 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("settings.invalid", problem.GetProperty("code").GetString());
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("slotIntervalMinutes", out _));
        Assert.True(errors.TryGetProperty("cancellationCutoffHours", out _));
    }

    [Theory]
    [InlineData(Seed.Driton, Seed.Driton, true)]    // Staff: own appointment
    [InlineData(Seed.Driton, Seed.Arben, false)]    // Staff: a colleague's, read-only
    [InlineData(Seed.Vjosa, Seed.Arben, true)]      // Reception: everyone's
    [InlineData(Seed.Arben, Seed.Driton, true)]     // Owner: everyone's
    public async Task Appointment_shows_whether_the_user_may_change_it(int userStaffId, int appointmentStaffId, bool canEdit)
    {
        var appointmentId = await TestData.AddSeedAppointmentAsync(Fixture, appointmentStaffId, 10, "+38344100100");
        await using var session = await LoginAsync(userStaffId, "someone@example.test");

        var appointment = await session.Client.GetFromJsonAsync<JsonElement>($"/api/staff/appointments/{appointmentId}", Ct);

        Assert.Equal(appointmentStaffId, appointment.GetProperty("staffId").GetInt32());
        Assert.Equal(canEdit, appointment.GetProperty("canEdit").GetBoolean());
    }

    /// <summary>A user as the login cookie describes them.</summary>
    private static ClaimsPrincipal User(int shopId, int staffId, string role) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "1"),
            new Claim(AppClaimTypes.ShopId, shopId.ToString()),
            new Claim(AppClaimTypes.StaffId, staffId.ToString()),
            new Claim(ClaimTypes.Role, role)
        ], authenticationType: "Test"));

    private async Task<bool> MayEditAsync(ClaimsPrincipal user, int shopId, int staffId)
    {
        var authorization = Fixture.Factory.Services.GetRequiredService<IAuthorizationService>();
        var result = await authorization.AuthorizeAsync(user, new StaffCalendarResource(shopId, staffId), Policies.CanEditAppointment);
        return result.Succeeded;
    }

    [Fact]
    public async Task Staff_cannot_move_a_colleagues_appointment_or_push_their_own_into_a_colleagues_calendar()
    {
        var shopId = await QueryDbAsync(db => db.Shops.Select(s => s.Id).SingleAsync(Ct));
        var driton = User(shopId, Seed.Driton, "Staff");

        // A move is allowed only if the user may edit the appointment where it is AND where it goes.
        Assert.False(await MayEditAsync(driton, shopId, Seed.Arben));                                       // colleague's
        Assert.True(await MayEditAsync(driton, shopId, Seed.Driton) && await MayEditAsync(driton, shopId, Seed.Driton)); // own, same column
        Assert.False(await MayEditAsync(driton, shopId, Seed.Driton) && await MayEditAsync(driton, shopId, Seed.Arben)); // own -> colleague

        var vjosa = User(shopId, Seed.Vjosa, "Reception");
        Assert.True(await MayEditAsync(vjosa, shopId, Seed.Driton) && await MayEditAsync(vjosa, shopId, Seed.Arben));
    }

    [Fact]
    public async Task Nobody_may_edit_another_shops_appointment_whatever_their_role()
    {
        var other = await TestData.AddSecondShopAsync(Fixture);
        var seedShopId = await QueryDbAsync(db => db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync(Ct));

        var otherOwner = User(other.ShopId, other.OwnerStaffId, "Owner");

        Assert.True(await MayEditAsync(otherOwner, other.ShopId, other.OwnerStaffId));
        Assert.False(await MayEditAsync(otherOwner, seedShopId, Seed.Arben));
        Assert.False(await MayEditAsync(User(seedShopId, Seed.Arben, "Owner"), other.ShopId, other.OwnerStaffId));
    }
}
