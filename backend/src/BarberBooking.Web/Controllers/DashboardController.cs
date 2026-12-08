using BarberBooking.Application.Common;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Models;
using BarberBooking.Web.Security;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using System.Security.Claims;

namespace BarberBooking.Web.Controllers;

/// <summary>The staff dashboard. For now a placeholder that proves the login works; the React app replaces it.</summary>
[Authorize(Policy = Policies.CanUseCalendar)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DashboardController(IStringLocalizer<SharedResource> T) : Controller
{
    [HttpGetOrHead(SitePages.Dashboard)]
    public IActionResult Index()
    {
        ViewData["Title"] = T["Dashboard.Title"];
        ViewData["HideMobileCta"] = true;
        var name = User.FindFirstValue(AppClaimTypes.DisplayName) ?? User.Identity?.Name ?? "";
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        return View(new DashboardPageModel(name, role));
    }
}
