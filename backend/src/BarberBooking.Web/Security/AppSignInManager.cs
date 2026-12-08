using BarberBooking.Application.Common;
using BarberBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Security;

/// <summary>
/// Identity's sign-in manager with one extra rule: a login may only be used while it belongs to an
/// active staff member. A login with no staff row (or a deactivated one) gets the same "wrong email or
/// password" answer as everyone else, so nothing about the account is revealed.
/// </summary>
public sealed class AppSignInManager(
    UserManager<AppUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<AppUser> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<AppUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<AppUser> confirmation,
    IApplicationDbContext db)
    : SignInManager<AppUser>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    public override async Task<bool> CanSignInAsync(AppUser user)
    {
        if (!await base.CanSignInAsync(user))
            return false;

        // Before login there is no shop yet, so the tenant filter is ignored (see AppUserClaimsPrincipalFactory).
        var activeStaff = await db.Staff.AsNoTracking().IgnoreQueryFilters([TenantFilter.Name]).AnyAsync(s => s.UserId == user.Id && s.IsActive);
        if (!activeStaff)
            Logger.LogWarning("User {UserId} has no active staff member and cannot sign in", user.Id);
        return activeStaff;
    }
}
