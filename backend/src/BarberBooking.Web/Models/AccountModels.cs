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

/// <summary>Placeholder dashboard page until the React dashboard arrives.</summary>
public sealed record DashboardPageModel(string DisplayName, string Role);
