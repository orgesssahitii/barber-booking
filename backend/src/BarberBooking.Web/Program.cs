using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using BarberBooking.Application;
using BarberBooking.Application.Common;
using BarberBooking.Infrastructure;
using BarberBooking.Web.Api;
using BarberBooking.Web.Diagnostics;
using BarberBooking.Web.Emails;
using BarberBooking.Web.Frontend;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Media;
using BarberBooking.Web.Realtime;
using BarberBooking.Web.Security;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.WebEncoders;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Logging: Serilog, configured in the "Serilog" section of appsettings (console everywhere, a daily file in
// Development). Every event carries the environment; request events also carry the request id.
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName));

// Add services to the container.
builder.Services.AddControllersWithViews();

// Website languages: Albanian (default) and English, chosen by the URL prefix only (/sq, /en).
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var cultures = SiteLanguage.All.Select(l => l.Culture).ToList();
    options.DefaultRequestCulture = new RequestCulture(SiteLanguage.Default.CultureName);
    options.SupportedCultures = cultures;
    options.SupportedUICultures = cultures;
    options.RequestCultureProviders = [new PathCultureProvider()];
});
// Write ë, ç etc. as real characters in HTML instead of &#xEB; (readable source, same for SEO).
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

// API: errors as ProblemDetails (RFC 9457), enums as text ("Monday" instead of 1).
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// A malformed query value (e.g. serviceId=abc) becomes a plain 400, which UseStatusCodePages turns into
// ProblemDetails, instead of an exception page in Development.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddOpenApi();

builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection(SiteOptions.Section));

// React islands (booking widget, later the dashboard): <vite-entry> tag helper + the build's manifest.
builder.Services.Configure<ViteOptions>(builder.Configuration.GetSection(ViteOptions.Section));
builder.Services.AddSingleton<ViteManifest>();
builder.Services.AddHttpContextAccessor();

var connectionString = builder.Configuration.GetConnectionString("BarberBooking")
    ?? throw new InvalidOperationException("Connection string 'BarberBooking' is not configured.");
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ICurrentShop, CurrentShop>();
builder.Services.AddApplication();
// Placeholder seed data only where it belongs; Production gets the real shop data.
builder.Services.AddInfrastructure(connectionString,
    seedPlaceholderData: builder.Environment.IsDevelopment() || builder.Environment.IsStaging());

// Uploaded images: processing (SkiaSharp) + storage (local folder, served under /media).
builder.Services.AddMedia(builder.Configuration);
if (builder.Configuration.GetValue("Media:CleanupUnusedImages", defaultValue: true))
    builder.Services.AddHostedService<UnusedImageCleanupService>();

// Email: written to an outbox in the same transaction as the change, sent by a background service.
builder.Services.AddEmails(builder.Configuration);

// Abuse protection for public booking, cancel and reschedule.
builder.Services.AddPublicRateLimits(builder.Configuration);

// Staff logins: Identity + cookie, antiforgery for the cookie-authenticated API, named policies.
builder.Services.AddStaffAuthentication();
builder.Services.AddScoped<CalendarAccess>();

// Live calendar updates (SignalR). Same JSON conventions as the API (enums as text).
builder.Services.AddSignalR().AddJsonProtocol(options =>
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton<ICalendarNotifier, SignalRCalendarNotifier>();

var app = builder.Build();

// One summary line per request (method, path, status, time) instead of the framework's many lines.
app.UseSerilogRequestLogging(options =>
{
    // Path only, never the query string: secrets travel there (the staff set-password link's ?token=).
    options.IncludeQueryInRequestPath = false;
    options.EnrichDiagnosticContext = (diagnostics, http) =>
    {
        diagnostics.Set("RequestId", http.TraceIdentifier);
        diagnostics.Set("ClientIp", http.Connection.RemoteIpAddress?.ToString());
    };
});

// Inside request logging: a cancelled request is logged as one quiet 499 line, not as an error.
app.UseMiddleware<ClientAbortMiddleware>();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// Only for /api: bodyless error responses (400/404/405...) get a ProblemDetails body, and outside
// Development unhandled exceptions return ProblemDetails instead of the HTML error page.
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), api =>
{
    if (!app.Environment.IsDevelopment())
        api.UseExceptionHandler();
    api.UseStatusCodePages();
});

// Website: empty error responses (e.g. 404 for an unknown address) show the styled error page,
// keeping the original status code.
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api"), site =>
    site.UseStatusCodePagesWithReExecute("/error/{0}"));

if (app.Environment.IsDevelopment())
{
    // OpenAPI document at /openapi/v1.json and Swagger UI at /swagger (Development only).
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "BarberBooking API v1"));
}

app.UseHttpsRedirection();

// Uploaded images (/media/...): before routing, so they cost no more than a static file.
app.UseMediaFiles();

app.UseRequestLocalization();
app.UseRouting();

// Hubs: refuse WebSocket/negotiate requests from other sites (no CORS or antiforgery header there).
app.UseMiddleware<SameOriginHubMiddleware>();

// Who is calling (reads the login cookie), then whether they may (policies on the endpoint).
// The rate limiter sits in between: it can count uploads per login, and still stops floods before authorization.
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapStaticAssets();

app.MapPublicApi();
app.MapStaffApi();
if (app.Environment.IsDevelopment())
    app.MapDevelopmentApi();   // POST /api/dev/test-email
// A connection ends when its login expires, instead of living on with an expired identity.
app.MapHub<CalendarHub>(CalendarHub.Path, options => options.CloseOnAuthenticationExpiration = true);

// Website pages use attribute routes (SiteController + SitePages).
app.MapControllers();

// Redirects answer HEAD as well as GET: uptime monitors and link checkers often send HEAD.
string[] getOrHead = [HttpMethods.Get, HttpMethods.Head];

// "/" goes to the default language. Temporary (302): the choice of default may change later.
app.MapMethods("/", getOrHead, () => Results.Redirect(SitePages.Path(SitePage.Home, SiteLanguage.Default)))
    .ExcludeFromDescription();

// Albanian addresses from the original plan without the /sq prefix: permanent redirects.
foreach (var (from, to) in SitePages.LegacyRedirects)
    app.MapMethods(from, getOrHead, () => Results.Redirect(to, permanent: true)).ExcludeFromDescription();

// A login for the placeholder owner (from user secrets), where the placeholder data is seeded too.
if (app.Environment.IsDevelopment() || app.Environment.IsStaging())
    await app.EnsureDevelopmentOwnerAsync();

app.Run();
