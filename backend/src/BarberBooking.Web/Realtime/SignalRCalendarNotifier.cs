using BarberBooking.Application.Common;
using Microsoft.AspNetCore.SignalR;

namespace BarberBooking.Web.Realtime;

/// <summary>
/// Sends calendar changes to the shop's SignalR group. A failure here must never undo or fail the booking
/// (it is already committed), so errors are logged and swallowed; clients also refresh on reconnect.
/// </summary>
public sealed class SignalRCalendarNotifier(IHubContext<CalendarHub> hub, ILogger<SignalRCalendarNotifier> logger) : ICalendarNotifier
{
    public async Task NotifyAsync(CalendarChange change, CancellationToken cancellationToken = default)
    {
        try
        {
            await hub.Clients.Group(CalendarHub.ShopGroup(change.ShopId)).SendAsync(
                CalendarHub.CalendarChanged,
                new CalendarChangedEvent(change.Kind, change.StaffIds, change.Dates, change.AppointmentId, change.Source),
                CancellationToken.None);   // the change happened; tell people even if this request is aborted
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not send calendar change {Kind} for shop {ShopId}", change.Kind, change.ShopId);
        }
    }
}
