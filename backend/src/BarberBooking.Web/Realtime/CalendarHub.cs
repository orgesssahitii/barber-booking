using BarberBooking.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace BarberBooking.Web.Realtime;

/// <summary>What open calendars receive ("calendarChanged"). No personal data; clients reload what they show.</summary>
public sealed record CalendarChangedEvent(
    string Kind,
    IReadOnlyList<int> StaffIds,
    IReadOnlyList<DateOnly> Dates,
    int? AppointmentId,
    BarberBooking.Domain.Enums.BookingSource? Source);

/// <summary>
/// Live calendar updates. Authentication is the normal login cookie: the browser sends it with the
/// negotiate request and the WebSocket handshake, both same-origin. Each connection joins its shop's group
/// (from the shop_id claim, never from anything the client sends), so a shop only hears about itself.
/// Server -> client only: clients have no methods to call.
/// </summary>
[Authorize(Policy = Policies.CanUseCalendar)]
public sealed class CalendarHub : Hub
{
    public const string Path = "/hubs/calendar";
    public const string CalendarChanged = "calendarChanged";

    public static string ShopGroup(int shopId) => $"shop:{shopId}";

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.ShopId() is { } shopId)
            await Groups.AddToGroupAsync(Context.ConnectionId, ShopGroup(shopId));
        await base.OnConnectedAsync();
    }
}
