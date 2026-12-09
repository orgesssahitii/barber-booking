using BarberBooking.Infrastructure.Identity;
using BarberBooking.Infrastructure.Persistence;
using BarberBooking.Web.Localization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BarberBooking.Web.Security;

/// <summary>
/// Staff logins: ASP.NET Core Identity (users in our database) + an encrypted cookie. Customers never log in.
/// </summary>
public static class StaffAuthentication
{
    public const string AuthCookieName = "__Host-bb.auth";
    public const string AntiforgeryCookieName = "__Host-bb.af";
    public const string AntiforgeryHeaderName = "X-XSRF-TOKEN";

    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);
    public static readonly TimeSpan RememberMeLifetime = TimeSpan.FromDays(14);

    public static IServiceCollection AddStaffAuthentication(this IServiceCollection services)
    {
        // The cookie schemes Identity uses (application cookie = the login).
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();

        services.AddIdentityCore<AppUser>(options =>
            {
                // Length beats complexity rules (NIST SP 800-63B): at least 10 characters, no "must contain
                // a symbol" rules that push people towards "Password1!".
                options.Password.RequiredLength = 10;
                options.Password.RequiredUniqueChars = 4;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                // 5 wrong passwords in a row -> the account is locked for 15 minutes.
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;

                options.User.RequireUniqueEmail = true;
                // Staff are invited by the owner; the invite link proves the email, no separate confirmation.
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddSignInManager<AppSignInManager>()
            .AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>()
            .AddEntityFrameworkStores<BarberBookingDbContext>()
            .AddDefaultTokenProviders();

        // The settings use cases manage logins through this (they never see Identity itself).
        services.AddScoped<BarberBooking.Application.Common.IStaffLogins, StaffLogins>();

        services.ConfigureApplicationCookie(options =>
        {
            // __Host- prefix: the browser only accepts this cookie if it is Secure, has Path=/ and no Domain,
            // so a sibling subdomain can never set or overwrite it.
            options.Cookie.Name = AuthCookieName;
            options.Cookie.HttpOnly = true;                           // JavaScript (and so XSS) cannot read it
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;  // HTTPS only
            options.Cookie.SameSite = SameSiteMode.Lax;               // not sent on cross-site POST/fetch
            options.Cookie.Path = "/";

            options.ExpireTimeSpan = SessionLifetime;
            options.SlidingExpiration = true;   // each request in the second half of the lifetime renews it

            options.LoginPath = SitePages.Login(SiteLanguage.Default);
            options.LogoutPath = SitePages.Logout(SiteLanguage.Default);
            options.ReturnUrlParameter = "returnUrl";

            options.Events.OnSigningIn = context =>
            {
                // "Remember me": a persistent cookie that lives 14 days (sliding) instead of 12 hours.
                if (context.Properties.IsPersistent)
                {
                    var issued = context.Properties.IssuedUtc ?? context.Options.TimeProvider!.GetUtcNow();
                    context.Properties.ExpiresUtc = issued.Add(RememberMeLifetime);
                }
                return Task.CompletedTask;
            };

            // Pages get the usual redirect to the login page; the API and the SignalR hub get a 401/403
            // ProblemDetails instead (a fetch() following a redirect to an HTML login page helps nobody).
            options.Events.OnRedirectToLogin = context =>
            {
                if (IsApiRequest(context.Request))
                    return WriteProblemAsync(context.HttpContext, StatusCodes.Status401Unauthorized,
                        "Unauthorized", "Please log in.", "auth.unauthenticated");

                context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                if (IsApiRequest(context.Request))
                    return WriteProblemAsync(context.HttpContext, StatusCodes.Status403Forbidden,
                        "Forbidden", "You are not allowed to do this.", "auth.forbidden");

                // A page: plain 403, shown by the styled error page (status code pages).
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        // How often the cookie is checked against the database (security stamp). At that moment the claims
        // are rebuilt too, and a changed password / revoked login ends the session.
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(5));

        // Antiforgery (CSRF protection) for the login forms and the cookie-authenticated API.
        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = AntiforgeryCookieName;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.HeaderName = AntiforgeryHeaderName;
        });

        services.AddStaffPolicies();
        return services;
    }

    private static bool IsApiRequest(HttpRequest request) =>
        request.Path.StartsWithSegments("/api") || request.Path.StartsWithSegments("/hubs");

    internal static Task WriteProblemAsync(HttpContext http, int status, string title, string detail, string code)
    {
        http.Response.StatusCode = status;
        return http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = detail,
                Extensions = { ["code"] = code }
            }
        }).AsTask();
    }
}
