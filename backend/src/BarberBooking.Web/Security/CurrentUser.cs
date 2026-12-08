using System.Security.Claims;
using BarberBooking.Application.Common;

namespace BarberBooking.Web.Security;

/// <summary>
/// The logged-in user of the current request (Identity user id from the login cookie), or null for
/// customers on the public site, background jobs and startup code (no HttpContext).
/// </summary>
public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public string? UserId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            return user?.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        }
    }
}
