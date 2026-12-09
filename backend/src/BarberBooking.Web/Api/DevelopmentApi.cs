using System.Globalization;
using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using BarberBooking.Web.Emails.Test;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Site;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Api;

/// <summary>Helpers for local development. Mapped only in the Development environment (see Program.cs).</summary>
public static class DevelopmentApi
{
    public sealed record TestEmailRequest(string? To, string? Language);

    public static IEndpointRouteBuilder MapDevelopmentApi(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/dev/test-email", SendTestEmail)
            .WithTags("Development")
            .WithSummary("Queue a test email (to = any address; language = sq|en). Open smtp4dev to see it.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesValidationProblem();
        return app;
    }

    private static async Task<IResult> SendTestEmail(
        TestEmailRequest request,
        IOptions<SiteOptions> site,
        IApplicationDbContext db,
        IEmailOutbox outbox,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.To) || !request.To.Contains('@'))
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["An email address is required."] });

        var shop = await db.Shops.Where(s => s.Slug == site.Value.ShopSlug)
            .Select(s => new { s.Id, s.TimeZone }).SingleAsync(cancellationToken);
        var language = SiteLanguage.FromCode(request.Language) ?? SiteLanguage.Default;
        var written = ShopTime.ToLocal(clock.GetUtcNow().UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(shop.TimeZone));

        await outbox.QueueAsync(new EmailRequest(
            shop.Id, EmailKind.Test, $"test:{Guid.NewGuid():N}", language.Code, request.To, null,
            new TestEmail(request.To.Split('@')[0], written.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)))
        {
            Secret = ManageTokens.Create()
        }, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Accepted((string?)null);
    }
}
