using BarberBooking.Application.Media;
using BarberBooking.Application.Settings.GetShopSettings;
using BarberBooking.Application.Settings.Invitations;
using BarberBooking.Application.Settings.Profile;
using BarberBooking.Application.Settings.ServiceCatalog;
using BarberBooking.Application.Settings.Team;
using BarberBooking.Application.Settings.UpdateShopSettings;
using BarberBooking.Domain.Enums;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Security;
using BarberBooking.Web.Site;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Api;

/// <summary>
/// The owner's settings: shop rules + opening hours, services, staff and their set-password links. Mapped inside
/// the /api/staff group, so login + antiforgery apply; on top of that every endpoint needs CanManageSettings (Owner).
/// </summary>
public static class SettingsApi
{
    public static RouteGroupBuilder MapSettingsApi(this RouteGroupBuilder staffApi)
    {
        var group = staffApi.MapGroup("/settings").RequireAuthorization(Policies.CanManageSettings);

        group.MapGet("", GetSettings)
            .WithName("GetShopSettings")
            .WithSummary("The shop's settings and opening hours (Owner only).")
            .Produces<ShopSettingsDto>();

        group.MapPut("", UpdateSettings)
            .WithName("UpdateShopSettings")
            .WithSummary("Change the slot interval, the customers' cancellation cutoff and (optionally) the opening hours of the whole week.")
            .Produces<ShopSettingsDto>()
            .ProducesValidationProblem();

        group.MapGet("/profile", GetProfile)
            .WithName("GetShopProfile")
            .WithSummary("What the website, emails and search engines show about the shop.")
            .Produces<ShopProfileDto>();

        group.MapPut("/profile", UpdateProfile)
            .WithName("UpdateShopProfile")
            .WithSummary("Replace the shop profile. mapLocation: coordinates or a Google Maps link; empty = no map.")
            .Produces<ShopProfileDto>()
            .ProducesValidationProblem();

        group.MapImageUploads();
        group.MapGallery();

        group.MapGet("/profile/images", GetProfileImages)
            .WithName("GetShopImages")
            .WithSummary("The uploaded logo, square icon and home-page photo (null = default / placeholder).")
            .Produces<ShopBrandingDto>();

        group.MapPut("/profile/images/{slot}", SetProfileImage)
            .WithName("SetShopImage")
            .WithSummary("Use an uploaded image as logo, logoMark or hero. The image it replaces is deleted.")
            .Produces<ShopBrandingDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/profile/images/{slot}", RemoveProfileImage)
            .WithName("RemoveShopImage")
            .WithSummary("Back to the default logo / no hero photo. The image is deleted.")
            .Produces<ShopBrandingDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/images/{id:int}", DiscardImage)
            .WithName("DiscardImage")
            .WithSummary("Delete an upload that is not used anywhere (409 image.in_use otherwise).")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/services", ListServices)
            .WithName("ListSettingsServices")
            .WithSummary("Departments and every service (also hidden ones) with the staff who offer them.")
            .Produces<ServiceCatalogDto>();

        group.MapPost("/services", CreateService)
            .WithName("CreateService")
            .Produces<SettingsServiceDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        group.MapPut("/services/{id:int}", UpdateService)
            .WithName("UpdateService")
            .Produces<SettingsServiceDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/services/{id:int}", DeleteService)
            .WithName("DeleteService")
            .WithSummary("Delete a service that was never booked; 409 service.in_use otherwise (hide it instead).")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/staff", ListStaff)
            .WithName("ListSettingsStaff")
            .WithSummary("Every staff member (also inactive) with departments, services, shifts and login status.")
            .Produces<IReadOnlyList<SettingsStaffDto>>();

        group.MapPost("/staff", CreateStaff)
            .WithName("CreateStaff")
            .Produces<SettingsStaffDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        group.MapPut("/staff/{id:int}", UpdateStaff)
            .WithName("UpdateStaff")
            .WithSummary("Change a staff member. 409 staff.has_future_appointments when deactivating someone with bookings ahead.")
            .Produces<SettingsStaffDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/staff/{id:int}/invitation", CreateInvitation)
            .WithName("CreateStaffInvitation")
            .WithSummary("A one-time set-password link (48 hours) for this person. Shown once: only its hash is stored.")
            .Produces<InvitationLinkDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/staff/{id:int}/invitation", RevokeInvitation)
            .WithName("RevokeStaffInvitation")
            .WithSummary("The open set-password link stops working.")
            .Produces<SettingsStaffDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }

    // ---------- shop ----------

    private static async Task<IResult> GetSettings(GetShopSettingsHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).ToResponse();

    private static async Task<IResult> UpdateSettings(
        UpdateShopSettingsRequest request, UpdateShopSettingsHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new UpdateShopSettingsCommand(
            request.SlotIntervalMinutes ?? 0, request.CancellationCutoffHours ?? -1, request.OpeningHours, request.ReminderHours, request.NotifyMeOfOnlineBookings), cancellationToken)).ToResponse();

    // ---------- profile ----------

    private static async Task<IResult> GetProfile(ShopProfileHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAsync(cancellationToken)).ToResponse();

    private static async Task<IResult> UpdateProfile(UpdateShopProfileRequest request, ShopProfileHandler handler, CancellationToken cancellationToken) =>
        (await handler.UpdateAsync(request.ToCommand(), cancellationToken)).ToResponse();

    // ---------- profile images ----------

    private static async Task<IResult> GetProfileImages(ShopImagesHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.GetAsync(cancellationToken));

    private static async Task<IResult> SetProfileImage(string slot, SetShopImageRequest request, ShopImagesHandler handler, CancellationToken cancellationToken)
    {
        if (ParseSlot(slot) is not { } parsed)
            return TypedResults.NotFound();
        if (request.ImageId is not { } imageId)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["imageId"] = ["Required."] },
                extensions: new Dictionary<string, object?> { ["code"] = "image.missing" });
        }
        return (await handler.SetAsync(parsed, imageId, cancellationToken)).ToResponse();
    }

    private static async Task<IResult> RemoveProfileImage(string slot, ShopImagesHandler handler, CancellationToken cancellationToken) =>
        ParseSlot(slot) is { } parsed ? (await handler.RemoveAsync(parsed, cancellationToken)).ToResponse() : TypedResults.NotFound();

    private static async Task<IResult> DiscardImage(int id, ImageUploads uploads, CancellationToken cancellationToken)
    {
        var result = await uploads.DiscardAsync(id, cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
    }

    /// <summary>"logo", "logoMark", "hero" (any case); names only, never numbers.</summary>
    private static ShopImageSlot? ParseSlot(string slot) =>
        slot.All(char.IsAsciiLetter) && Enum.TryParse<ShopImageSlot>(slot, ignoreCase: true, out var parsed) ? parsed : null;

    // ---------- services ----------

    private static async Task<IResult> ListServices(ServiceCatalogHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.ListAsync(cancellationToken));

    private static async Task<IResult> CreateService(SaveServiceRequest request, ServiceCatalogHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.CreateAsync(request.ToCommand(), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created($"/api/staff/settings/services/{result.Value.Id}", result.Value)
            : result.Error!.ToProblem();
    }

    private static async Task<IResult> UpdateService(int id, SaveServiceRequest request, ServiceCatalogHandler handler, CancellationToken cancellationToken) =>
        (await handler.UpdateAsync(id, request.ToCommand(), cancellationToken)).ToResponse();

    private static async Task<IResult> DeleteService(int id, ServiceCatalogHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.DeleteAsync(id, cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
    }

    // ---------- staff ----------

    private static async Task<IResult> ListStaff(TeamHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.ListAsync(cancellationToken));

    private static async Task<IResult> CreateStaff(SaveStaffRequest request, TeamHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.CreateAsync(request.ToCommand(), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created($"/api/staff/settings/staff/{result.Value.Id}", result.Value)
            : result.Error!.ToProblem();
    }

    private static async Task<IResult> UpdateStaff(int id, SaveStaffRequest request, TeamHandler handler, CancellationToken cancellationToken) =>
        (await handler.UpdateAsync(id, request.ToCommand(), cancellationToken)).ToResponse();

    /// <summary>
    /// The response carries the link with the secret. It is never logged and cannot be fetched again: lost link = new link.
    /// The link's language decides the set-password page's language.
    /// </summary>
    private static async Task<IResult> CreateInvitation(
        int id, CreateInvitationRequest request, StaffInvitationsHandler handler, HttpContext http,
        IOptions<SiteOptions> site, CancellationToken cancellationToken)
    {
        var result = await handler.CreateAsync(new CreateInvitationCommand(id, request.Email), cancellationToken);
        if (!result.IsSuccess)
            return result.Error!.ToProblem();

        http.Response.Headers.CacheControl = "no-store";
        var language = SiteLanguage.FromCode(request.Language) ?? SiteLanguage.Default;
        var url = site.Value.AbsoluteUrl(http.Request, SitePages.Invitation(language) + "?token=" + result.Value.Token);
        return TypedResults.Created($"/api/staff/settings/staff/{id}",
            new InvitationLinkDto(url, result.Value.ExpiresUtc, result.Value.Staff));
    }

    private static async Task<IResult> RevokeInvitation(int id, StaffInvitationsHandler handler, CancellationToken cancellationToken) =>
        (await handler.RevokeAsync(id, cancellationToken)).ToResponse();

    internal static IResult ToResponse<T>(this Application.Common.Result<T> result) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
}

/// <summary>Nullable so a missing field is a validation error instead of silently 0. openingHours: null = unchanged.</summary>
/// <summary>ReminderHours, NotifyMeOfOnlineBookings: omitted = unchanged (older clients).</summary>
public sealed record UpdateShopSettingsRequest(int? SlotIntervalMinutes, int? CancellationCutoffHours, IReadOnlyList<OpeningHoursDto>? OpeningHours,
    int? ReminderHours = null, bool? NotifyMeOfOnlineBookings = null);

public sealed record SetShopImageRequest(int? ImageId);

/// <summary>The whole profile; an empty or missing optional field is cleared.</summary>
public sealed record UpdateShopProfileRequest(
    string? Name,
    string? Phone,
    string? Email,
    string? Address,
    string? DescriptionSq,
    string? DescriptionEn,
    string? InstagramUrl,
    string? FacebookUrl,
    string? TikTokUrl,
    string? MapLocation)
{
    public UpdateShopProfileCommand ToCommand() =>
        new(Name, Phone, Email, Address, DescriptionSq, DescriptionEn, InstagramUrl, FacebookUrl, TikTokUrl, MapLocation);
}

public sealed record SaveServiceRequest(
    int? DepartmentId,
    string? Name,
    string? NameEn,
    string? Description,
    string? DescriptionEn,
    int? DurationMinutes,
    int? BufferAfterMinutes,
    decimal? Price,
    bool? ShowOnWebsite,
    bool? IsActive,
    IReadOnlyList<int>? StaffIds)
{
    public SaveServiceCommand ToCommand() => new(
        DepartmentId ?? 0, Name, NameEn, Description, DescriptionEn,
        DurationMinutes ?? 0, BufferAfterMinutes ?? 0, Price ?? -1m,
        ShowOnWebsite ?? true, IsActive ?? true, StaffIds ?? []);
}

public sealed record SaveStaffRequest(
    string? DisplayName,
    StaffRole? Role,
    string? Color,
    bool? IsActive,
    IReadOnlyList<int>? DepartmentIds,
    IReadOnlyList<int>? ServiceIds,
    IReadOnlyList<ShiftDto>? WorkingHours)
{
    /// <summary>A missing role becomes an invalid one (rejected), never silently "Staff".</summary>
    public SaveStaffCommand ToCommand() => new(
        DisplayName, Role ?? (StaffRole)(-1), Color, IsActive ?? true,
        DepartmentIds ?? [], ServiceIds ?? [], WorkingHours ?? []);
}

/// <summary>language: "sq" (default) or "en", the language of the page the link opens.</summary>
public sealed record CreateInvitationRequest(string? Email, string? Language);

public sealed record InvitationLinkDto(string Url, DateTime ExpiresUtc, SettingsStaffDto Staff);
