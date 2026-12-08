namespace BarberBooking.Web.Diagnostics;

/// <summary>
/// When the browser cancels a request it no longer needs (the dashboard drops an outdated calendar fetch,
/// a tab is closed), the work in progress is cancelled too, and SQL Server or EF Core throws. That is not
/// a server error: answer 499 ("client closed request", the nginx convention; nobody reads it) and log it
/// quietly, so real errors stand out in the logs.
/// </summary>
public sealed class ClientAbortMiddleware(RequestDelegate next, ILogger<ClientAbortMiddleware> logger)
{
    public const int ClientClosedRequest = 499;

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug(exception, "Request {Method} {Path} cancelled by the client", context.Request.Method, context.Request.Path);
            if (!context.Response.HasStarted)
                context.Response.StatusCode = ClientClosedRequest;
        }
    }
}
