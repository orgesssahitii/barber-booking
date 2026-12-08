using BarberBooking.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace BarberBooking.Web.Security;

/// <summary>
/// Something in a staff member's calendar (an appointment, a time off): whose shop and whose calendar.
/// </summary>
public sealed record StaffCalendarResource(int ShopId, int StaffId);

/// <summary>"May change this calendar item": behind the CanEditAppointment and CanEditTimeOff policies.</summary>
public sealed class EditStaffCalendarRequirement : IAuthorizationRequirement;

/// <summary>
/// Resource-based rule: a role alone cannot decide it, the appointment matters too.
/// Owner and Reception may change every appointment of their shop; Staff only those in their own calendar.
/// Moving an appointment to another staff member is checked twice (old and new calendar), so a Staff user
/// can neither take a colleague's booking nor push their own into a colleague's column.
/// </summary>
public sealed class StaffCalendarAuthorizationHandler : AuthorizationHandler<EditStaffCalendarRequirement, StaffCalendarResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, EditStaffCalendarRequirement requirement, StaffCalendarResource resource)
    {
        var user = context.User;

        // Defence in depth: the query filters already hide other shops' appointments.
        if (user.ShopId() != resource.ShopId)
            return Task.CompletedTask;

        if (user.IsInRole(nameof(StaffRole.Owner)) || user.IsInRole(nameof(StaffRole.Reception)))
            context.Succeed(requirement);
        else if (user.IsInRole(nameof(StaffRole.Staff)) && user.StaffId() == resource.StaffId)
            context.Succeed(requirement);

        // Not calling Succeed = denied (other handlers could still succeed; Fail() would veto them all).
        return Task.CompletedTask;
    }
}
