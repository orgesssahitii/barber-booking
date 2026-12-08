using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace BarberBooking.Web.Security;

/// <summary>
/// Named authorization policies. Endpoints ask for a capability ("can manage settings"), never for role
/// names, so who may do what is decided here in one place.
/// </summary>
public static class Policies
{
    /// <summary>Settings, prices, staff, gallery: Owner.</summary>
    public const string CanManageSettings = nameof(CanManageSettings);

    /// <summary>Every booking of both departments: Owner and Reception.</summary>
    public const string CanManageAllBookings = nameof(CanManageAllBookings);

    /// <summary>The dashboard calendar at all: every staff role.</summary>
    public const string CanUseCalendar = nameof(CanUseCalendar);

    /// <summary>
    /// Change one appointment (status, time, staff): Owner/Reception any in their shop, Staff only their own.
    /// Resource-based: call IAuthorizationService.AuthorizeAsync(user, new StaffCalendarResource(...), CanEditAppointment).
    /// </summary>
    public const string CanEditAppointment = nameof(CanEditAppointment);

    /// <summary>Add or remove time off: Owner/Reception for anyone in their shop, Staff for themselves. Resource-based like above.</summary>
    public const string CanEditTimeOff = nameof(CanEditTimeOff);

    public static IServiceCollection AddStaffPolicies(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, StaffCalendarAuthorizationHandler>();

        services.AddAuthorizationBuilder()
            .AddPolicy(CanEditAppointment, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AppClaimTypes.ShopId)
                .AddRequirements(new EditStaffCalendarRequirement()))
            .AddPolicy(CanEditTimeOff, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AppClaimTypes.ShopId)
                .AddRequirements(new EditStaffCalendarRequirement()))
            .AddPolicy(CanManageSettings, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AppClaimTypes.ShopId)
                .RequireRole(nameof(StaffRole.Owner)))
            .AddPolicy(CanManageAllBookings, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AppClaimTypes.ShopId)
                .RequireRole(nameof(StaffRole.Owner), nameof(StaffRole.Reception)))
            .AddPolicy(CanUseCalendar, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AppClaimTypes.ShopId)
                .RequireRole(nameof(StaffRole.Owner), nameof(StaffRole.Reception), nameof(StaffRole.Staff)));
        return services;
    }
}
