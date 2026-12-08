using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Common;
using Microsoft.AspNetCore.Authorization;

namespace BarberBooking.Web.Security;

/// <summary>The resource-based calendar rules for the current request's user (see StaffCalendarAuthorizationHandler).</summary>
public sealed class CalendarAccess(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorization, ICurrentShop currentShop)
{
    public async Task<bool> CanEditAsync(int staffId, string policy)
    {
        var user = httpContextAccessor.HttpContext?.User;
        if (user is null)
            return false;
        var result = await authorization.AuthorizeAsync(user, new StaffCalendarResource(currentShop.RequiredShopId(), staffId), policy);
        return result.Succeeded;
    }

    public async Task<StaffAppointmentDto> WithCanEditAsync(StaffAppointmentDto appointment) =>
        appointment with { CanEdit = await CanEditAsync(appointment.StaffId, Policies.CanEditAppointment) };

    public async Task<IReadOnlyList<StaffAppointmentDto>> WithCanEditAsync(IReadOnlyList<StaffAppointmentDto> appointments)
    {
        var result = new List<StaffAppointmentDto>(appointments.Count);
        foreach (var appointment in appointments)
            result.Add(await WithCanEditAsync(appointment));
        return result;
    }
}
