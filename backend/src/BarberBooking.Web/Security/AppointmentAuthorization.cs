using BarberBooking.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace BarberBooking.Web.Security;

/// <summary>What the rule needs to know about an appointment: whose shop and whose calendar it is in.</summary>
public sealed record AppointmentResource(int ShopId, int StaffId);

/// <summary>"May change this appointment": the requirement behind the CanEditAppointment policy.</summary>
public sealed class EditAppointmentRequirement : IAuthorizationRequirement;

/// <summary>
/// Resource-based rule: a role alone cannot decide it, the appointment matters too.
/// Owner and Reception may change every appointment of their shop; Staff only those in their own calendar.
/// Moving an appointment to another staff member is checked twice (old and new calendar), so a Staff user
/// can neither take a colleague's booking nor push their own into a colleague's column.
/// </summary>
public sealed class AppointmentAuthorizationHandler : AuthorizationHandler<EditAppointmentRequirement, AppointmentResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, EditAppointmentRequirement requirement, AppointmentResource resource)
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
