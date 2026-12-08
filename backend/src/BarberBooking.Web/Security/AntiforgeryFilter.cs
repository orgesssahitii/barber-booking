using Microsoft.AspNetCore.Antiforgery;

namespace BarberBooking.Web.Security;

/// <summary>
/// CSRF protection for the cookie-authenticated API. The browser sends the login cookie with every request
/// to our site, whoever started it; only our own JavaScript can read the antiforgery request token and put
/// it in the X-XSRF-TOKEN header. Requests that change something (POST/PUT/PATCH/DELETE) without a valid
/// token get a 400 ProblemDetails. Reading (GET/HEAD) must never change data, so it needs no token.
/// </summary>
public sealed class AntiforgeryFilter(IAntiforgery antiforgery, ILogger<AntiforgeryFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var method = http.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method))
            return await next(context);

        try
        {
            await antiforgery.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException exception)
        {
            logger.LogWarning("Antiforgery check failed for {Method} {Path}: {Reason}", method, http.Request.Path, exception.Message);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid antiforgery token",
                detail: "The request is missing a valid X-XSRF-TOKEN header. Reload the page and try again.",
                extensions: new Dictionary<string, object?> { ["code"] = "antiforgery.invalid" });
        }

        return await next(context);
    }
}
