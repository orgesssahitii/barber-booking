using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Localization;

namespace BarberBooking.Web.Localization;

/// <summary>
/// The language comes only from the URL's first segment (/sq/..., /en/...). No cookies or browser
/// headers: every URL always shows the same language, which is what search engines expect.
/// Anything else (API, static files) gets the default culture.
/// The error page is re-executed at /error/..., so there the original address decides (a 404 under /en is English).
/// </summary>
public sealed class PathCultureProvider : RequestCultureProvider
{
    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var path = httpContext.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath
                   ?? httpContext.Features.Get<IExceptionHandlerPathFeature>()?.Path
                   ?? httpContext.Request.Path.Value;

        var segments = path?.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var language = SiteLanguage.FromCode(segments is { Length: > 0 } ? segments[0] : null);

        return Task.FromResult(language is null
            ? null
            : new ProviderCultureResult(language.CultureName));
    }
}
