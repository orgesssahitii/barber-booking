using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Api;

/// <summary>"RateLimiting:PublicWrites" in appsettings.json.</summary>
public sealed class PublicWriteLimitOptions
{
    public const string Section = "RateLimiting:PublicWrites";

    public int PermitLimit { get; set; } = 10;
    public int WindowSeconds { get; set; } = 60;
}

/// <summary>"RateLimiting:Uploads" in appsettings.json.</summary>
public sealed class UploadLimitOptions
{
    public const string Section = "RateLimiting:Uploads";

    public int PermitLimit { get; set; } = 60;
    public int WindowSeconds { get; set; } = 600;
}

/// <summary>
/// Abuse protection for the public endpoints that write (book, cancel, reschedule): a fixed window per
/// client IP. Over the limit: 429 ProblemDetails with Retry-After.
/// Behind a reverse proxy (Phase 4) add UseForwardedHeaders, otherwise every client shares the proxy's IP.
/// </summary>
public static class PublicRateLimits
{
    public const string PublicWrites = "public-writes";

    /// <summary>
    /// Image uploads: decoding and resizing costs CPU and memory, so even a logged-in owner (or a stolen session)
    /// gets a budget: per login, else per address. 60 per 10 minutes is plenty for filling a gallery.
    /// Needs UseAuthentication before UseRateLimiter, so the login is known here.
    /// </summary>
    public const string Uploads = "uploads";

    public static IServiceCollection AddPublicRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PublicWriteLimitOptions>(configuration.GetSection(PublicWriteLimitOptions.Section));
        services.Configure<UploadLimitOptions>(configuration.GetSection(UploadLimitOptions.Section));

        services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(PublicWrites, httpContext =>
            {
                var settings = httpContext.RequestServices.GetRequiredService<IOptions<PublicWriteLimitOptions>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.PermitLimit,
                        Window = TimeSpan.FromSeconds(settings.WindowSeconds),
                        QueueLimit = 0
                    });
            });

            limiter.AddPolicy(Uploads, httpContext =>
            {
                var settings = httpContext.RequestServices.GetRequiredService<IOptions<UploadLimitOptions>>().Value;
                var user = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
                return RateLimitPartition.GetFixedWindowLimiter(
                    user is not null ? $"user:{user}" : $"ip:{httpContext.Connection.RemoteIpAddress}",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.PermitLimit,
                        Window = TimeSpan.FromSeconds(settings.WindowSeconds),
                        QueueLimit = 0
                    });
            });

            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = async (context, cancellationToken) =>
            {
                var http = context.HttpContext;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter =
                        Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                http.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(PublicRateLimits))
                    .LogWarning("Rate limit hit for {Path} from {ClientIp}", http.Request.Path, http.Connection.RemoteIpAddress);

                await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = http,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests",
                        Detail = "Too many requests. Please wait a few minutes and try again.",
                        Extensions = { ["code"] = "rate_limit.exceeded" }
                    }
                });
            };
        });

        return services;
    }
}
