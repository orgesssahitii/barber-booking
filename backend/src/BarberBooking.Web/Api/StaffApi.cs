using System.Security.Claims;
using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Calendar.GetCalendar;
using BarberBooking.Application.Calendar.GetCalendarSetup;
using BarberBooking.Application.Calendar.QuickAdd;
using BarberBooking.Application.Calendar.TimeOff;
using BarberBooking.Application.Calendar.UpdateAppointment;
using BarberBooking.Application.Common;
using BarberBooking.Application.Customers.SearchCustomers;
using BarberBooking.Application.Settings.GetShopSettings;
using BarberBooking.Application.Settings.UpdateShopSettings;
using BarberBooking.Domain.Enums;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using static BarberBooking.Web.Api.StaffApiFormats;

namespace BarberBooking.Web.Api;

/// <summary>
/// Endpoints for the staff dashboard. All need a login (cookie); everything that changes data also needs
/// the antiforgery header (see <see cref="AntiforgeryFilter"/>). The shop always comes from the login
/// (ICurrentShop + query filters), never from the request.
/// </summary>
public static class StaffApi
{
    public static IEndpointRouteBuilder MapStaffApi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/staff")
            .WithTags("Staff")
            .RequireAuthorization(Policies.CanUseCalendar)
            .AddEndpointFilter<AntiforgeryFilter>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/me", GetMe)
            .WithName("GetCurrentStaff")
            .WithSummary("The logged-in user: staff member, role, shop and dashboard language.")
            .Produces<StaffMeDto>();

        group.MapGet("/antiforgery", GetAntiforgeryToken)
            .WithName("GetAntiforgeryToken")
            .WithSummary("A request token to send in the X-XSRF-TOKEN header on POST/PUT/PATCH/DELETE.")
            .Produces<AntiforgeryTokenDto>();

        group.MapPut("/me/language", SetLanguage)
            .WithName("SetDashboardLanguage")
            .WithSummary("Remember the dashboard language (sq or en) for this user.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem();

        group.MapGet("/settings", GetSettings)
            .RequireAuthorization(Policies.CanManageSettings)
            .WithName("GetShopSettings")
            .WithSummary("The shop's settings (Owner only).")
            .Produces<ShopSettingsDto>();

        group.MapPut("/settings", UpdateSettings)
            .RequireAuthorization(Policies.CanManageSettings)
            .WithName("UpdateShopSettings")
            .WithSummary("Change the slot interval and the customers' cancellation cutoff (Owner only).")
            .Produces<ShopSettingsDto>()
            .ProducesValidationProblem();

        group.MapGet("/calendar-setup", GetCalendarSetup)
            .WithName("GetCalendarSetup")
            .WithSummary("What the calendar needs once: shop clock settings, opening hours, departments, services, staff with shifts.")
            .Produces<CalendarSetupDto>();

        group.MapGet("/appointments", GetCalendar)
            .WithName("GetCalendar")
            .WithSummary("Appointments between two local dates (yyyy-MM-dd, inclusive, max 42 days), optionally one department or staff member.")
            .Produces<IReadOnlyList<StaffAppointmentDto>>()
            .ProducesValidationProblem();

        group.MapGet("/appointments/{id:int}", GetAppointment)
            .WithName("GetStaffAppointment")
            .WithSummary("One appointment of the user's shop, with canEdit for the current user.")
            .Produces<StaffAppointmentDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/appointments", QuickAdd)
            .WithName("QuickAddAppointment")
            .WithSummary("Add a booking taken by phone, Instagram or walk-in. 409 booking.slot_taken (never allowed) or " +
                "booking.needs_confirmation (send again with overrideWarnings = true).")
            .Produces<StaffAppointmentDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPatch("/appointments/{id:int}", UpdateAppointment)
            .WithName("UpdateStaffAppointment")
            .WithSummary("Move (startLocal and/or staffId) or change the status (Completed, NoShow, Cancelled, Booked). " +
                "Needs the rowVersion the client last saw.")
            .Produces<StaffAppointmentDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/customers", SearchCustomers)
            .WithName("SearchCustomers")
            .WithSummary("Autocomplete: customers by name or phone (at least 2 characters), at most 10, most recent first.")
            .Produces<IReadOnlyList<CustomerSearchResultDto>>();

        group.MapGet("/time-off", GetTimeOff)
            .WithName("GetTimeOff")
            .WithSummary("Time off overlapping two local dates (yyyy-MM-dd, inclusive), optionally one staff member.")
            .Produces<IReadOnlyList<TimeOffDto>>()
            .ProducesValidationProblem();

        group.MapPost("/time-off", AddTimeOff)
            .WithName("AddTimeOff")
            .WithSummary("Add time off (Staff for themselves, Owner/Reception for anyone). Returns the booked appointments inside it.")
            .Produces<AddTimeOffResult>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/time-off/{id:int}", DeleteTimeOff)
            .WithName("DeleteTimeOff")
            .WithSummary("Remove time off (Staff their own, Owner/Reception anyone's).")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    // ---------- the user ----------

    private static async Task<IResult> GetMe(ClaimsPrincipal user, UserManager<AppUser> users)
    {
        var appUser = await users.GetUserAsync(user);
        if (appUser is null)
            return TypedResults.Unauthorized();

        return TypedResults.Ok(new StaffMeDto(
            appUser.Id,
            appUser.Email,
            user.FindFirstValue(AppClaimTypes.DisplayName) ?? appUser.UserName ?? "",
            user.FindFirstValue(ClaimTypes.Role) ?? "",
            user.ShopId() ?? 0,
            user.StaffId() ?? 0,
            appUser.PreferredLanguage));
    }

    private static IResult GetAntiforgeryToken(HttpContext http, IAntiforgery antiforgery)
    {
        // Also (re)sets the antiforgery cookie; the token pairs with that cookie and this user.
        var tokens = antiforgery.GetAndStoreTokens(http);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new AntiforgeryTokenDto(tokens.RequestToken!, tokens.HeaderName!));
    }

    private static async Task<IResult> SetLanguage(SetLanguageRequest request, ClaimsPrincipal user, UserManager<AppUser> users)
    {
        var language = SiteLanguage.FromCode(request.Language);
        if (language is null)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["language"] = ["Use 'sq' or 'en'."] },
                extensions: new Dictionary<string, object?> { ["code"] = "language.invalid" });
        }

        var appUser = await users.GetUserAsync(user);
        if (appUser is null)
            return TypedResults.Unauthorized();

        appUser.PreferredLanguage = language.Code;
        await users.UpdateAsync(appUser);
        return TypedResults.NoContent();
    }

    // ---------- settings ----------

    private static async Task<IResult> GetSettings(GetShopSettingsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    private static async Task<IResult> UpdateSettings(
        UpdateShopSettingsRequest request, UpdateShopSettingsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new UpdateShopSettingsCommand(request.SlotIntervalMinutes ?? 0, request.CancellationCutoffHours ?? -1), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    // ---------- appointments ----------

    private static async Task<IResult> GetCalendarSetup(GetCalendarSetupHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    private static async Task<IResult> GetCalendar(
        string? from, string? to, int? departmentId, int? staffId, bool? includeCancelled,
        GetCalendarHandler handler, CalendarAccess access, CancellationToken cancellationToken)
    {
        if (!TryParseDate(from, out var fromDate))
            return Invalid("from", "A date in the format yyyy-MM-dd is required.");
        var toDate = fromDate;
        if (to is not null && !TryParseDate(to, out toDate))
            return Invalid("to", "Use the format yyyy-MM-dd.");

        var result = await handler.HandleAsync(
            new GetCalendarQuery(fromDate, toDate, departmentId, staffId, includeCancelled ?? false), cancellationToken);
        if (!result.IsSuccess)
            return result.Error!.ToProblem();

        return TypedResults.Ok(await access.WithCanEditAsync(result.Value));
    }

    private static async Task<IResult> GetAppointment(
        int id, StaffAppointments appointments, CalendarAccess access, CancellationToken cancellationToken)
    {
        var appointment = await appointments.LoadOneAsync(id, cancellationToken);
        if (appointment is null)
            return StaffAppointments.NotFound().ToProblem();
        return TypedResults.Ok(await access.WithCanEditAsync(appointment));
    }

    private static async Task<IResult> QuickAdd(
        QuickAddRequest request, QuickAddAppointmentHandler handler, CalendarAccess access, CancellationToken cancellationToken)
    {
        if (!TryParseLocal(request.StartLocal, out var startLocal))
            return Invalid("startLocal", "The shop's local time is required, e.g. 2027-06-08T10:00.");
        if (request.StaffId is not { } staffId)
            return Invalid("staffId", "Choose a staff member.");

        // Staff may add bookings to their own column only; Owner/Reception to anyone's.
        if (!await access.CanEditAsync(staffId, Policies.CanEditAppointment))
            return Forbidden();

        var result = await handler.HandleAsync(new QuickAddAppointmentCommand(
            request.CustomerPhone, request.CustomerName, request.ServiceId ?? 0, staffId, startLocal,
            request.Source ?? BookingSource.Phone, request.Notes, request.OverrideWarnings), cancellationToken);
        if (!result.IsSuccess)
            return result.Error!.ToProblem();

        var created = await access.WithCanEditAsync(result.Value);
        return TypedResults.Created($"/api/staff/appointments/{created.Id}", created);
    }

    /// <summary>
    /// Authorization first, on the appointment as it is now and (for a move) on the target staff member.
    /// If it changes between this check and the save, the rowVersion no longer matches and the save is refused.
    /// </summary>
    private static async Task<IResult> UpdateAppointment(
        int id, UpdateAppointmentRequest request, StaffAppointments appointments, UpdateStaffAppointmentHandler handler,
        CalendarAccess access, CancellationToken cancellationToken)
    {
        DateTime? startLocal = null;
        if (request.StartLocal is not null)
        {
            if (!TryParseLocal(request.StartLocal, out var parsed))
                return Invalid("startLocal", "Use the shop's local time, e.g. 2027-06-08T10:00.");
            startLocal = parsed;
        }

        var current = await appointments.LoadOneAsync(id, cancellationToken);
        if (current is null)
            return StaffAppointments.NotFound().ToProblem();
        if (!await access.CanEditAsync(current.StaffId, Policies.CanEditAppointment))
            return Forbidden();
        if (request.StaffId is { } targetStaffId && targetStaffId != current.StaffId
            && !await access.CanEditAsync(targetStaffId, Policies.CanEditAppointment))
            return Forbidden();

        var result = await handler.HandleAsync(new UpdateStaffAppointmentCommand(
            id, request.RowVersion, request.Status, request.StaffId, startLocal, request.OverrideWarnings), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(await access.WithCanEditAsync(result.Value)) : result.Error!.ToProblem();
    }

    // ---------- customers ----------

    private static async Task<IResult> SearchCustomers(string? search, SearchCustomersHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(search, cancellationToken));

    // ---------- time off ----------

    private static async Task<IResult> GetTimeOff(
        string? from, string? to, int? staffId, TimeOffHandlers handler, CalendarAccess access, CancellationToken cancellationToken)
    {
        if (!TryParseDate(from, out var fromDate))
            return Invalid("from", "A date in the format yyyy-MM-dd is required.");
        var toDate = fromDate;
        if (to is not null && !TryParseDate(to, out toDate))
            return Invalid("to", "Use the format yyyy-MM-dd.");

        var result = await handler.ListAsync(fromDate, toDate, staffId, cancellationToken);
        if (!result.IsSuccess)
            return result.Error!.ToProblem();

        var items = new List<TimeOffDto>(result.Value.Count);
        foreach (var item in result.Value)
            items.Add(item with { CanEdit = await access.CanEditAsync(item.StaffId, Policies.CanEditTimeOff) });
        return TypedResults.Ok(items);
    }

    private static async Task<IResult> AddTimeOff(
        AddTimeOffRequest request, TimeOffHandlers handler, CalendarAccess access, CancellationToken cancellationToken)
    {
        if (request.StaffId is not { } staffId)
            return Invalid("staffId", "Choose a staff member.");
        if (!TryParseLocal(request.StartLocal, out var startLocal))
            return Invalid("startLocal", "The shop's local time is required, e.g. 2027-06-08T09:00.");
        if (!TryParseLocal(request.EndLocal, out var endLocal))
            return Invalid("endLocal", "The shop's local time is required, e.g. 2027-06-08T13:00.");
        if (!await access.CanEditAsync(staffId, Policies.CanEditTimeOff))
            return Forbidden();

        var result = await handler.AddAsync(new AddTimeOffCommand(staffId, startLocal, endLocal, request.Reason), cancellationToken);
        if (!result.IsSuccess)
            return result.Error!.ToProblem();

        var added = result.Value with { TimeOff = result.Value.TimeOff with { CanEdit = true } };
        return TypedResults.Created($"/api/staff/time-off/{added.TimeOff.Id}", added);
    }

    private static async Task<IResult> DeleteTimeOff(
        int id, TimeOffHandlers handler, CalendarAccess access, CancellationToken cancellationToken)
    {
        var timeOff = await handler.FindAsync(id, cancellationToken);
        if (timeOff is null)
            return TimeOffHandlers.NotFound().ToProblem();
        if (!await access.CanEditAsync(timeOff.StaffId, Policies.CanEditTimeOff))
            return Forbidden();

        var result = await handler.DeleteAsync(id, cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
    }

    private static IResult Forbidden() =>
        TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden",
            detail: "You can only change your own calendar.",
            extensions: new Dictionary<string, object?> { ["code"] = "auth.forbidden" });
}
