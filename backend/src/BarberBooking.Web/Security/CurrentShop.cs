using BarberBooking.Application.Common;

namespace BarberBooking.Web.Security;

/// <summary>
/// <see cref="ICurrentShop"/> for web requests: the shop a public use case chose (slug / manage token),
/// else the logged-in user's shop_id claim, else none. Also works without a request (startup code calls Use).
/// </summary>
public sealed class CurrentShop(IHttpContextAccessor httpContextAccessor) : ICurrentShop
{
    private int? _used;

    public int? ShopId
    {
        get
        {
            if (_used is not null)
                return _used;
            var user = httpContextAccessor.HttpContext?.User;
            return user?.Identity?.IsAuthenticated == true ? user.ShopId() : null;
        }
    }

    public void Use(int shopId)
    {
        if (_used is { } used && used != shopId)
            throw new InvalidOperationException($"This request already works in shop {used}; it cannot switch to shop {shopId}.");
        _used = shopId;
    }
}
