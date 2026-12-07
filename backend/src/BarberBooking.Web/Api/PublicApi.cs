using System.Globalization;
using BarberBooking.Application.Booking.GetAvailableSlots;
using BarberBooking.Application.Shops.GetPublicShop;

namespace BarberBooking.Web.Api;

/// <summary>Read-only endpoints for the public website and the booking widget (no login).</summary>
public static class PublicApi
{
    public static IEndpointRouteBuilder MapPublicApi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public/{slug}").WithTags("Public");

        group.MapGet("/", GetShop)
            .WithName("GetPublicShop")
            .WithSummary("Shop info, opening hours, departments with their services and staff.")
            .Produces<PublicShopDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/slots", GetSlots)
            .WithName("GetAvailableSlots")
            .WithSummary("Free start times for a service on a date (yyyy-MM-dd). Omit staffId for anyone available.")
            .Produces<GetAvailableSlotsResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetShop(
        string slug, GetPublicShopHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(slug, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    private static async Task<IResult> GetSlots(
        string slug,
        int? serviceId,
        int? staffId,
        string? date,
        GetAvailableSlotsHandler handler,
        CancellationToken cancellationToken)
    {
        // Parse the date ourselves so only the unambiguous ISO format is accepted, whatever the server culture.
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var localDate))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["date"] = ["A date in the format yyyy-MM-dd is required."]
            });
        }

        var result = await handler.HandleAsync(
            new GetAvailableSlotsQuery(slug, serviceId ?? 0, staffId, localDate), cancellationToken);

        return result.IsSuccess
            ? TypedResults.Ok(result.Value)
            : (result.Error! with { FieldErrors = RenameFields(result.Error.FieldErrors, SlotsQueryNames) }).ToProblem();
    }

    /// <summary>Query property name -> the query string parameter the caller actually sent.</summary>
    private static readonly Dictionary<string, string> SlotsQueryNames = new()
    {
        [nameof(GetAvailableSlotsQuery.ShopSlug)] = "slug",
        [nameof(GetAvailableSlotsQuery.ServiceId)] = "serviceId",
        [nameof(GetAvailableSlotsQuery.StaffId)] = "staffId",
        [nameof(GetAvailableSlotsQuery.LocalDate)] = "date"
    };

    private static IReadOnlyDictionary<string, string[]>? RenameFields(
        IReadOnlyDictionary<string, string[]>? fieldErrors, Dictionary<string, string> names) =>
        fieldErrors?.ToDictionary(e => names.GetValueOrDefault(e.Key, e.Key), e => e.Value);
}
