namespace BarberBooking.Web.Realtime;

/// <summary>
/// Cross-site WebSocket hijacking guard. WebSockets are not covered by CORS, and the antiforgery header
/// cannot be added to a WebSocket handshake. Browsers always send an Origin header there, so we refuse any
/// hub request whose Origin is not this site. (SameSite=Lax already keeps the cookie off most cross-site
/// requests; this does not rely on browser behaviour.) Requests without Origin are not from a browser page.
/// </summary>
public sealed class SameOriginHubMiddleware(RequestDelegate next, ILogger<SameOriginHubMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/hubs")
            && context.Request.Headers.Origin is { Count: > 0 } origin
            && !IsSameOrigin(origin.ToString(), context.Request))
        {
            logger.LogWarning("Refused hub request from origin {Origin}", origin.ToString());
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await next(context);
    }

    private static bool IsSameOrigin(string origin, HttpRequest request) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && string.Equals(uri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase);
}
