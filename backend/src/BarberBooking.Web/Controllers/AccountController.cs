using BarberBooking.Application.Common;
using BarberBooking.Application.Settings.Invitations;
using BarberBooking.Web.Api;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Models;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace BarberBooking.Web.Controllers;

/// <summary>
/// Staff login, logout and the set-password page of an invitation (server-rendered, Albanian and English).
/// There is no sign-up: the owner invites staff.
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

    // ---------- invitation (set password) ----------

    [HttpGetOrHead(SitePages.InvitationSq)]
    [HttpGetOrHead(SitePages.InvitationEn)]
    [HttpGetOrHead(SitePages.ResetPasswordSq)]
    [HttpGetOrHead(SitePages.ResetPasswordEn)]
    public async Task<IActionResult> Invitation(string? token, [FromServices] StaffInvitationsHandler invitations, CancellationToken cancellationToken)
    {
        var invitation = await invitations.FindAsync(token, cancellationToken);
        return InvitationView(invitation, token, error: null);
    }

    /// <summary>
    /// Sets the password, uses the link up and logs the person in. Rate limited like the public booking writes:
    /// guessing a 256-bit link is hopeless anyway, but nobody should be able to hammer the password hasher.
    /// </summary>
    [HttpPost(SitePages.InvitationSq)]
    [HttpPost(SitePages.InvitationEn)]
    [HttpPost(SitePages.ResetPasswordSq)]
    [HttpPost(SitePages.ResetPasswordEn)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(PublicRateLimits.PublicWrites)]
    [ActionName(nameof(Invitation))]
    public async Task<IActionResult> InvitationPost(
        [FromForm] InvitationForm form, [FromServices] StaffInvitationsHandler invitations, CancellationToken cancellationToken)
    {
        var invitation = await invitations.FindAsync(form.Token, cancellationToken);
        if (invitation is null)
            return InvitationView(null, null, error: null);
        if (string.IsNullOrEmpty(form.Password) || form.Password != form.ConfirmPassword)
            return InvitationView(invitation, form.Token, T["Invite.Mismatch"]);

        var result = await invitations.AcceptAsync(form.Token, form.Password, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error!.Code == "invitation.password_invalid"
                ? InvitationView(invitation, form.Token, T["Invite.PasswordInvalid"])
                : InvitationView(null, null, error: null);
        }

        // SetPassword changed the security stamp: every other session of this person ends at its next cookie
        // check (someone who knew the old password is out). Whoever was logged in on this device (e.g. the
        // owner testing the link) is logged out first.
        var user = await userManager.FindByIdAsync(result.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await signInManager.SignOutAsync();
        if (user is null || !await signInManager.CanSignInAsync(user))
            return LocalRedirect(SitePages.Login(SiteLanguage.Current));

        // The person read the link's page in this language: the dashboard starts in it too (changeable there).
        if (user.PreferredLanguage is null)
        {
            user.PreferredLanguage = SiteLanguage.Current.Code;
            await userManager.UpdateAsync(user);
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        logger.LogInformation("User {UserId} set a password from a {Link} link and logged in", user.Id,
            invitation.IsPasswordReset ? "password reset" : "invitation");
        return LocalRedirect(SitePages.Dashboard);
    }

    private ViewResult InvitationView(InvitationView? invitation, string? token, string? error)
    {
        // The token is in the address: no Referer header may carry it to the font CDN or anywhere else.
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var reset = Request.Path.Equals(SitePages.ResetPasswordSq, StringComparison.OrdinalIgnoreCase)
                    || Request.Path.Equals(SitePages.ResetPasswordEn, StringComparison.OrdinalIgnoreCase);
        string PagePath(SiteLanguage language) => reset ? SitePages.ResetPassword(language) : SitePages.Invitation(language);

        ViewData["Title"] = invitation?.IsPasswordReset == true ? T["Reset.Title"] : T["Invite.Title"];
        ViewData["SwitchUrl"] = PagePath(SiteLanguage.Current.Other) + (token is null ? "" : "?token=" + Uri.EscapeDataString(token));
        ViewData["HideMobileCta"] = true;
        if (invitation is null)
            Response.StatusCode = StatusCodes.Status404NotFound;
        return View(nameof(Invitation), new InvitationPageModel(invitation, invitation is null ? null : token, error, PagePath(SiteLanguage.Current)));
    }

    // ---------- forgot password ----------

    [HttpGetOrHead(SitePages.ForgotPasswordSq)]
    [HttpGetOrHead(SitePages.ForgotPasswordEn)]
    public IActionResult ForgotPassword() => ForgotPasswordView(new ForgotPasswordPageModel(null, Sent: false, Error: null));

    /// <summary>
    /// Always the same answer for a well-formed email, whether it belongs to an account or not, so the form cannot
    /// be used to find out who works where. Rate limited per IP address (plus one email per person per 5 minutes).
    /// </summary>
    [HttpPost(SitePages.ForgotPasswordSq)]
    [HttpPost(SitePages.ForgotPasswordEn)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(PublicRateLimits.PublicWrites)]
    [ActionName(nameof(ForgotPassword))]
    public async Task<IActionResult> ForgotPasswordPost(
        [FromForm] ForgotPasswordForm form, [FromServices] PasswordResetHandler resets, CancellationToken cancellationToken)
    {
        var email = form.Email?.Trim();
        if (string.IsNullOrEmpty(email) || !email.Contains('@'))
            return ForgotPasswordView(new ForgotPasswordPageModel(email, Sent: false, T["Forgot.Required"]));

        await resets.RequestAsync(email, SiteLanguage.Current.Code, cancellationToken);
        return ForgotPasswordView(new ForgotPasswordPageModel(email, Sent: true, Error: null));
    }

    private ViewResult ForgotPasswordView(ForgotPasswordPageModel model)
    {
        ViewData["Title"] = T["Forgot.Title"];
        ViewData["SwitchUrl"] = SitePages.ForgotPassword(SiteLanguage.Current.Other);
        ViewData["HideMobileCta"] = true;
        return View(nameof(ForgotPassword), model);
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
