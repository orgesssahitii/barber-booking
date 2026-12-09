using BarberBooking.Application.Settings.Invitations;
using BarberBooking.Web.Localization;

namespace BarberBooking.Web.Models;

/// <summary>The login form. Only what the form posts; the page adds the error and notices.</summary>
public sealed class LoginForm
{
    public string? Email { get; set; }
    public string? Password { get; set; }
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public sealed record LoginPageModel(LoginForm Form, string? Error, bool LoggedOut);

/// <summary>Logout page: asks to confirm while logged in, says "logged out" afterwards.</summary>
public sealed record LogoutPageModel(string? DisplayName);

/// <summary>The dashboard page: only the language; the React app loads everything else from /api/staff.</summary>
public sealed record DashboardPageModel(SiteLanguage Language);

/// <summary>What the set-password form posts. The token comes from the link's ?token= and rides along as a hidden field.</summary>
public sealed class InvitationForm
{
    public string? Token { get; set; }
    public string? Password { get; set; }
    public string? ConfirmPassword { get; set; }
}

/// <summary>
/// Invitation null = the link does not work (used, expired, replaced, unknown). FormPath: the address the page
/// was opened at (invitation or reset), where the form posts back.
/// </summary>
public sealed record InvitationPageModel(InvitationView? Invitation, string? Token, string? Error, string FormPath);

public sealed class ForgotPasswordForm
{
    public string? Email { get; set; }
}

/// <summary>Sent = the request was taken (the same answer whether or not the email belongs to an account).</summary>
public sealed record ForgotPasswordPageModel(string? Email, bool Sent, string? Error);
