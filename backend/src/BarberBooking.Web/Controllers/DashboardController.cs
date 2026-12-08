using System.Globalization;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Models;
using BarberBooking.Web.Security;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BarberBooking.Web.Controllers;

/// <summary>
/// The staff dashboard: one MVC page that mounts the React "admin" island. Every path under /admin returns
/// the same page, so a refresh or a bookmark of a calendar view (e.g. /admin/day/2027-06-08) works; React
/// Router then shows the right screen.
/// </summary>
[Authorize(Policy = Policies.CanUseCalendar)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DashboardController(UserManager<AppUser> users) : Controller
{
    [HttpGetOrHead(SitePages.Dashboard)]
    [HttpGetOrHead(SitePages.Dashboard + "/{**path}")]
    public async Task Index()
    {
        // /admin has no /sq or /en prefix: the language is the one the user chose in the dashboard
        // (remembered on their login), Albanian by default.
        var user = await users.GetUserAsync(User);
        var language = SiteLanguage.FromCode(user?.PreferredLanguage) ?? SiteLanguage.Default;

        Response.Headers["Referrer-Policy"] = "same-origin";

        // The culture is set here and the view rendered right away, inside this method: a culture set in an
        // async action is not carried back to the code that would otherwise render the view after it.
        var culture = language.Culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        await View(new DashboardPageModel(language)).ExecuteResultAsync(ControllerContext);
    }
}
