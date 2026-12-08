namespace BarberBooking.Application.Common;

/// <summary>
/// Our own claims in the login cookie, added at sign-in from the user's Staff row. The user id
/// (ClaimTypes.NameIdentifier) and the role (ClaimTypes.Role = StaffRole name) use the standard types.
/// </summary>
public static class AppClaimTypes
{
    public const string ShopId = "shop_id";
    public const string StaffId = "staff_id";
    public const string DisplayName = "display_name";
}
