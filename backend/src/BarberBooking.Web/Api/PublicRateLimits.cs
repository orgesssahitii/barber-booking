using System.Globalization;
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

/// <summary>
/// Abuse protection for the public endpoints that write (book, cancel, reschedule): a fixed window per
/// client IP. Over the limit: 429 ProblemDetails with Retry-After.
/// Behind a reverse proxy (Phase 4) add UseForwardedHeaders, otherwise every client shares the proxy's IP.
/// </summary>
public static class PublicRateLimits
{
    public const string PublicWrites = "public-writes";

    public static IServiceCollection AddPublicRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PublicWriteLimitOptions>(configuration.GetSection(PublicWriteLimitOptions.Section));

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
                        Detail = "Too many requests from this address. Please wait a minute and try again.",
                        Extensions = { ["code"] = "rate_limit.exceeded" }
                    }
                });
            };
        });

        return services;
    }
}
