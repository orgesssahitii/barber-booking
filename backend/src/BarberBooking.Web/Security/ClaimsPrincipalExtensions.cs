using System.Globalization;
using System.Security.Claims;
using BarberBooking.Application.Common;

namespace BarberBooking.Web.Security;

public static class ClaimsPrincipalExtensions
{
    public static int? UserId(this ClaimsPrincipal user) => IntClaim(user, ClaimTypes.NameIdentifier);

    public static int? ShopId(this ClaimsPrincipal user) => IntClaim(user, AppClaimTypes.ShopId);

    public static int? StaffId(this ClaimsPrincipal user) => IntClaim(user, AppClaimTypes.StaffId);

    private static int? IntClaim(ClaimsPrincipal user, string type) =>
        int.TryParse(user.FindFirstValue(type), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
}
