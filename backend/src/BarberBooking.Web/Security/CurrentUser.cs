using BarberBooking.Application.Common;

namespace BarberBooking.Web.Security;

/// <summary>
/// No login exists yet, so there is never a user. Phase 3: read the user id claim from
/// IHttpContextAccessor.HttpContext.User (ClaimTypes.NameIdentifier) once Identity is added.
/// </summary>
public sealed class CurrentUser : ICurrentUser
{
    public string? UserId => null;
}
