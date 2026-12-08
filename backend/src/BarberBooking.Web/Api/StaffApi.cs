using System.Security.Claims;
using BarberBooking.Application.Common;
using BarberBooking.Application.Calendar.GetStaffAppointment;
using BarberBooking.Application.Settings.GetShopSettings;
using BarberBooking.Application.Settings.UpdateShopSettings;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace BarberBooking.Web.Api;

public sealed record StaffMeDto(int UserId, string? Email, string DisplayName, string Role, int ShopId, int StaffId, string? Language);

public sealed record AntiforgeryTokenDto(string Token, string HeaderName);

public sealed record SetLanguageRequest(string? Language);

/// <summary>Nullable so a missing field is a validation error instead of silently 0.</summary>
public sealed record UpdateShopSettingsRequest(int? SlotIntervalMinutes, int? CancellationCutoffHours);

/// <summary>
/// Endpoints for the staff dashboard. All need a login (cookie); everything that changes data also needs
/// the antiforgery header (see <see cref="AntiforgeryFilter"/>).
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
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPut("/settings", UpdateSettings)
            .RequireAuthorization(Policies.CanManageSettings)
            .WithName("UpdateShopSettings")
            .WithSummary("Change the slot interval and the customers' cancellation cutoff (Owner only).")
            .Produces<ShopSettingsDto>()
            .ProducesValidationProblem();

        group.MapGet("/appointments/{id:int}", GetAppointment)
            .WithName("GetStaffAppointment")
            .WithSummary("One appointment of the user's shop, with canEdit for the current user.")
            .Produces<StaffAppointmentDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/settings", GetSettings)
            .RequireAuthorization(Policies.CanManageSettings)
            .WithName("GetShopSettings")
            .WithSummary("The shop's settings (Owner only).")
            .Produces<ShopSettingsDto>();

        return app;
    }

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

    private static async Task<IResult> UpdateSettings(
        UpdateShopSettingsRequest request, UpdateShopSettingsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new UpdateShopSettingsCommand(request.SlotIntervalMinutes ?? 0, request.CancellationCutoffHours ?? -1), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }

    private static async Task<IResult> GetAppointment(
        int id, ClaimsPrincipal user, ICurrentShop currentShop, GetStaffAppointmentHandler handler,
        IAuthorizationService authorization, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);
        if (!result.IsSuccess)
            return result.Error!.ToProblem();

        var appointment = result.Value;
        var canEdit = await authorization.AuthorizeAsync(
            user, new AppointmentResource(currentShop.RequiredShopId(), appointment.StaffId), Policies.CanEditAppointment);
        return TypedResults.Ok(appointment with { CanEdit = canEdit.Succeeded });
    }

    private static async Task<IResult> GetSettings(ClaimsPrincipal user, GetShopSettingsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
    }
}
