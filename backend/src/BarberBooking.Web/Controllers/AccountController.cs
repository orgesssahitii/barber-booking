using BarberBooking.Application.Common;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Models;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberBooking.Web.Controllers;

/// <summary>
/// Staff login and logout (server-rendered, Albanian and English). There is no sign-up: the owner invites staff.
/// </summary>
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AccountController(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    IPasswordHasher<AppUser> passwordHasher,
    IStringLocalizer<SharedResource> T,
    ILogger<AccountController> logger) : Controller
{
    [HttpGetOrHead(SitePages.LoginSq)]
    [HttpGetOrHead(SitePages.LoginEn)]
    public IActionResult Login(string? returnUrl, bool loggedOut = false)
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirect(SafeReturnUrl(returnUrl));

        return LoginView(new LoginForm { ReturnUrl = returnUrl }, error: null, loggedOut);
    }

    [HttpPost(SitePages.LoginSq)]
    [HttpPost(SitePages.LoginEn)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login([FromForm] LoginForm form)
    {
        var email = form.Email?.Trim();
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(form.Password))
            return LoginView(form, T["Login.Required"], loggedOut: false);

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            // Unknown email: still hash the password once, so the answer takes as long as for a real account
            // (otherwise the response time tells an attacker which emails exist).
            passwordHasher.VerifyHashedPassword(TimingDummy.User, TimingDummy.Hash(passwordHasher), form.Password);
            logger.LogWarning("Login failed: unknown email");
            return LoginView(form, T["Login.Failed"], loggedOut: false);
        }

        var result = await signInManager.PasswordSignInAsync(user, form.Password, form.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            logger.LogInformation("User {UserId} logged in (remember me: {RememberMe})", user.Id, form.RememberMe);
            return LocalRedirect(SafeReturnUrl(form.ReturnUrl));
        }

        if (result.IsLockedOut)
            logger.LogWarning("Login refused: user {UserId} is locked out", user.Id);
        else
            logger.LogWarning("Login failed for user {UserId} ({Reason})", user.Id, result.IsNotAllowed ? "not allowed" : "wrong password");

        // Same message for an unknown email, a wrong password, a locked or deactivated account: the page
        // never confirms that an account exists.
        return LoginView(form, T["Login.Failed"], loggedOut: false);
    }

    [HttpGetOrHead(SitePages.LogoutSq)]
    [HttpGetOrHead(SitePages.LogoutEn)]
    public IActionResult Logout()
    {
        ViewData["Title"] = T["Logout.Title"];
        ViewData["SwitchUrl"] = SitePages.Logout(SiteLanguage.Current.Other);
        ViewData["HideMobileCta"] = true;
        var name = User.Identity?.IsAuthenticated == true ? User.FindFirst(AppClaimTypes.DisplayName)?.Value ?? User.Identity.Name : null;
        return View(new LogoutPageModel(name));
    }

    /// <summary>Logging out changes state, so it is a POST with an antiforgery token (a GET could be triggered by any image tag).</summary>
    [HttpPost(SitePages.LogoutSq)]
    [HttpPost(SitePages.LogoutEn)]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Logout))]
    public async Task<IActionResult> LogoutPost()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            logger.LogInformation("User {UserId} logged out", userManager.GetUserId(User));
            await signInManager.SignOutAsync();
        }
        return LocalRedirect(SitePages.Login(SiteLanguage.Current) + "?loggedOut=true");
    }

    private ViewResult LoginView(LoginForm form, string? error, bool loggedOut)
    {
        form.Password = null;   // never echo the password back into the page
        ViewData["Title"] = T["Login.Title"];
        ViewData["SwitchUrl"] = SitePages.Login(SiteLanguage.Current.Other);
        ViewData["HideMobileCta"] = true;
        return View(nameof(Login), new LoginPageModel(form, error, loggedOut));
    }

    /// <summary>
    /// Only addresses on this site ("/admin/..."), never "https://evil.example" or "//evil.example":
    /// otherwise a crafted login link would send the user to a look-alike site right after logging in (open redirect).
    /// </summary>
    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : SitePages.Dashboard;

    private static class TimingDummy
    {
        public static readonly AppUser User = new() { UserName = "timing-dummy" };
        private static string? _hash;

        public static string Hash(IPasswordHasher<AppUser> hasher) =>
            _hash ??= hasher.HashPassword(User, Guid.NewGuid().ToString("N"));
    }
}
