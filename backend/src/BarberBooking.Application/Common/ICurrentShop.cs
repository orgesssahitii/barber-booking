namespace BarberBooking.Application.Common;

/// <summary>
/// The shop (tenant) the current request works in. Every tenant-owned query is filtered to it by EF Core
/// global query filters, so a use case can never see another shop's rows by forgetting a WHERE.
/// - Staff requests: from the login's shop_id claim.
/// - Public requests (no login): set by the use case from the URL's slug or the manage token, via <see cref="Use"/>.
/// No shop known = tenant queries return nothing (fail closed, never "all shops").
/// </summary>
public interface ICurrentShop
{
    int? ShopId { get; }

    /// <summary>
    /// Public requests: work in this shop for the rest of the request (it wins over a login's claim, so a
    /// logged-in barber browsing another salon's booking page sees that salon). Staff endpoints never call this.
    /// Throws when the request already uses a different shop: one request, one shop.
    /// </summary>
    void Use(int shopId);
}

public static class CurrentShopExtensions
{
    /// <summary>The shop id for code that cannot run without one (staff endpoints behind a policy that requires shop_id).</summary>
    public static int RequiredShopId(this ICurrentShop currentShop) =>
        currentShop.ShopId ?? throw new InvalidOperationException("No current shop for this request.");
}

/// <summary>
/// Name of the EF Core query filter that limits tenant-owned entities to <see cref="ICurrentShop"/>.
/// Ignoring it (IgnoreQueryFilters([TenantFilter.Name])) is reserved for the few places that must find out
/// which shop something belongs to before a shop is known: login, manage tokens, the audit trail, the seed.
/// </summary>
public static class TenantFilter
{
    public const string Name = "Tenant";
}
