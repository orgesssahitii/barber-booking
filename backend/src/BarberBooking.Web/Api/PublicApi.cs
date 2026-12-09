using System.Globalization;
using System.Text.Json;
using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Booking.CreateAppointment;
using BarberBooking.Application.Booking.GetAvailableSlots;
using BarberBooking.Application.Booking.ManageAppointment;
using BarberBooking.Application.Common;
using BarberBooking.Application.Shops.GetPublicShop;

namespace BarberBooking.Web.Api;

/// <summary>Endpoints for the public website and the booking widget (no login).</summary>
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
            .WithSummary("Free start times for a service on a date (yyyy-MM-dd). Omit staffId for anyone available. " +
                "Pass the manage token when moving a booking, so its own time counts as free.")
            .Produces<GetAvailableSlotsResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/appointments", CreateAppointment)
            .WithName("CreateAppointment")
            .WithSummary("Book an appointment. 409 with the day's current free slots if the time was just taken.")
            .Produces<AppointmentConfirmation>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(PublicRateLimits.PublicWrites);

        // The customer's manage link. The token is the secret; no shop slug needed.
        var manage = app.MapGroup("/api/public/appointments/{token}").WithTags("Manage booking");

        manage.MapGet("/", GetAppointment)
            .WithName("GetAppointmentByToken")
            .WithSummary("The booking behind a manage link.")
            .Produces<AppointmentDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        manage.MapPost("/cancel", CancelAppointment)
            .WithName("CancelAppointment")
            .WithSummary("Cancel, allowed until the shop's cutoff (default 2 hours) before the start.")
            .Produces<AppointmentDetails>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(PublicRateLimits.PublicWrites);

        manage.MapPost("/reschedule", RescheduleAppointment)
            .WithName("RescheduleAppointment")
            .WithSummary("Move to a new start (same service). 409 with free slots if the time is taken.")
            .Produces<AppointmentDetails>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(PublicRateLimits.PublicWrites);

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
        string? token,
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
            new GetAvailableSlotsQuery(slug, serviceId ?? 0, staffId, localDate, token), cancellationToken);

        return result.IsSuccess
            ? TypedResults.Ok(result.Value)
            : (result.Error! with { FieldErrors = RenameFields(result.Error.FieldErrors, SlotsQueryNames) }).ToProblem();
    }

    private static async Task<IResult> CreateAppointment(
        string slug,
        CreateAppointmentRequest request,
        CreateAppointmentHandler handler,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        // Honeypot: a hidden form field people never see or fill. A bot that fills every field gets a
        // normal-looking "accepted" answer, but nothing is booked.
        if (!string.IsNullOrWhiteSpace(request.Website))
        {
            loggerFactory.CreateLogger(typeof(PublicApi))
                .LogWarning("Booking honeypot filled for shop {ShopSlug}; request ignored", slug);
            return TypedResults.Accepted((string?)null);
        }

        if (!TryParseStartLocal(request.StartLocal, out var startLocal, out var startOffset))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["startLocal"] = ["A start time like 2027-06-08T10:00 (shop local time) is required."]
            });
        }

        var command = new CreateAppointmentCommand(
            slug,
            request.ServiceId ?? 0,
            request.StaffId,
            startLocal,
            startOffset,
            request.CustomerName ?? "",
            request.CustomerPhone ?? "",
            request.CustomerEmail,
            request.Notes,
            string.IsNullOrWhiteSpace(request.Language) ? Bilingual.Albanian : request.Language.Trim().ToLowerInvariant());

        var result = await handler.HandleAsync(command, cancellationToken);
        if (!result.IsSuccess)
            return (result.Error! with { FieldErrors = RenameFields(result.Error.FieldErrors, BodyNames) }).ToProblem();

        var confirmation = result.Value;
        return TypedResults.Created($"/api/public/appointments/{confirmation.ManageToken}", confirmation);
    }

    private static async Task<IResult> GetAppointment(
        string token, GetAppointmentByTokenHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(token, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    private static async Task<IResult> CancelAppointment(
        string token, CancelAppointmentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(token, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    private static async Task<IResult> RescheduleAppointment(
        string token,
        RescheduleAppointmentRequest request,
        RescheduleAppointmentHandler handler,
        CancellationToken cancellationToken)
    {
        if (!TryParseStartLocal(request.StartLocal, out var startLocal, out var startOffset))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["startLocal"] = ["A start time like 2027-06-08T10:00 (shop local time) is required."]
            });
        }

        var result = await handler.HandleAsync(
            new RescheduleAppointmentCommand(token, startLocal, startOffset, request.StaffId), cancellationToken);

        return result.IsSuccess
            ? TypedResults.Ok(result.Value)
            : (result.Error! with { FieldErrors = RenameFields(result.Error.FieldErrors, BodyNames) }).ToProblem();
    }

    /// <summary>
    /// Accepts the shop's local wall-clock time with or without an offset. An offset is passed on so the
    /// handler can check it matches the shop's offset at that time.
    /// </summary>
    private static bool TryParseStartLocal(string? text, out DateTime wallClock, out TimeSpan? offset)
    {
        offset = null;
        wallClock = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string[] localFormats = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"];
        if (DateTime.TryParseExact(text, localFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out wallClock))
            return true;

        string[] offsetFormats = ["yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];
        if (DateTimeOffset.TryParseExact(text, offsetFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset))
        {
            wallClock = withOffset.DateTime;
            offset = withOffset.Offset;
            return true;
        }

        return false;
    }

    /// <summary>Command property name -> JSON field the caller sent (camelCase), except where they differ.</summary>
    private static readonly Dictionary<string, string> BodyNames = new()
    {
        [nameof(CreateAppointmentCommand.ShopSlug)] = "slug"
    };

    /// <summary>Query property name -> the query string parameter the caller actually sent.</summary>
    private static readonly Dictionary<string, string> SlotsQueryNames = new()
    {
        [nameof(GetAvailableSlotsQuery.ShopSlug)] = "slug",
        [nameof(GetAvailableSlotsQuery.ServiceId)] = "serviceId",
        [nameof(GetAvailableSlotsQuery.StaffId)] = "staffId",
        [nameof(GetAvailableSlotsQuery.LocalDate)] = "date",
        [nameof(GetAvailableSlotsQuery.ManageToken)] = "token"
    };

    private static IReadOnlyDictionary<string, string[]>? RenameFields(
        IReadOnlyDictionary<string, string[]>? fieldErrors, Dictionary<string, string> names) =>
        fieldErrors?.ToDictionary(
            e => names.TryGetValue(e.Key, out var name) ? name : JsonNamingPolicy.CamelCase.ConvertName(e.Key),
            e => e.Value);
}
