using System.Security.Claims;
using BarberBooking.Application.Common;
using BarberBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Security;

/// <summary>
/// Builds the identity stored in the login cookie. Identity adds the user id, user name, email and security
/// stamp; we add the staff member behind the login: shop_id, staff_id, display name and the role
/// (Staff.Role -> ClaimTypes.Role, so [Authorize] policies can use RequireRole).
/// Runs at login and again whenever the security stamp is re-validated (every few minutes), so a changed
/// role or a move to another department reaches the cookie without logging in again.
/// </summary>
public sealed class AppUserClaimsPrincipalFactory(
    UserManager<AppUser> userManager,
    IOptions<IdentityOptions> options,
    IApplicationDbContext db)
    : UserClaimsPrincipalFactory<AppUser>(userManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // Tenant filter ignored on purpose: this lookup is what decides the user's shop in the first place.
        var staff = await db.Staff.AsNoTracking()
            .IgnoreQueryFilters([TenantFilter.Name])
            .Where(s => s.UserId == user.Id)
            .Select(s => new { s.Id, s.ShopId, s.DisplayName, s.Role })
            .FirstOrDefaultAsync();

        if (staff is not null)
        {
            identity.AddClaims(
            [
                new Claim(AppClaimTypes.ShopId, staff.ShopId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new Claim(AppClaimTypes.StaffId, staff.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new Claim(AppClaimTypes.DisplayName, staff.DisplayName),
                new Claim(Options.ClaimsIdentity.RoleClaimType, staff.Role.ToString())
            ]);
        }

        return identity;
    }
}
