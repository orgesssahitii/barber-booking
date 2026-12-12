using BarberBooking.Application.Common;
using BarberBooking.Application.Gallery.Manage;
using Microsoft.AspNetCore.Mvc;

namespace BarberBooking.Web.Api;

/// <summary>
/// The owner's gallery, inside the settings group (login, Owner, antiforgery). Upload = multipart "file" +
/// "peoplePermission" (must be "true") + optional "departmentId"; one photo per request, so the page can show
/// progress per photo and a failed photo does not stop the others. Same rate limit and size limit as the other
/// uploads.
/// </summary>
public static class GalleryApi
{
    public static RouteGroupBuilder MapGallery(this RouteGroupBuilder settings)
    {
        var gallery = settings.MapGroup("/gallery");

        gallery.MapGet("", List)
            .WithName("GetGallery")
            .WithSummary("Every gallery photo (published or not) in display order.")
            .Produces<IReadOnlyList<GalleryItemDto>>();

        gallery.MapPost("", Upload)
            .WithName("UploadGalleryPhoto")
            .WithSummary("Upload a photo (hidden until published). Needs peoplePermission=true.")
            .RequireRateLimiting(PublicRateLimits.Uploads)
            .WithMetadata(new RequestSizeLimitAttribute(ImageUploadApi.MaxRequestBytes))
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<GalleryItemDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        gallery.MapPut("/order", Reorder)
            .WithName("ReorderGallery")
            .WithSummary("The new order: every photo id once.")
            .Produces<GalleryItemDto[]>()
            .ProducesValidationProblem();

        gallery.MapPut("/{id:int}", Update)
            .WithName("UpdateGalleryPhoto")
            .WithSummary("Caption (sq/en), department, published.")
            .Produces<GalleryItemDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        gallery.MapDelete("/{id:int}", Delete)
            .WithName("DeleteGalleryPhoto")
            .WithSummary("Delete the photo and its files.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return settings;
    }

    private static async Task<IResult> List(GalleryHandler handler, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.ListAsync(cancellationToken));

    private static async Task<IResult> Upload(HttpRequest request, GalleryHandler handler, CancellationToken cancellationToken)
    {
        var (form, file, problem) = await ImageUploadApi.ReadUploadAsync(request, cancellationToken);
        // The permission is checked before anything else (also before a missing-file answer).
        var permission = string.Equals(form?["peoplePermission"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
        if (!permission)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["peoplePermission"] = ["Confirm that you have permission from the people shown in the photo."] },
                extensions: new Dictionary<string, object?> { ["code"] = "gallery.permission_required" });
        }
        if (problem is not null)
            return problem;

        int? departmentId = null;
        var departmentText = form!["departmentId"].ToString();
        if (departmentText.Length > 0)
        {
            if (!int.TryParse(departmentText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                return TypedResults.ValidationProblem(
                    new Dictionary<string, string[]> { ["departmentId"] = ["Unknown department."] },
                    extensions: new Dictionary<string, object?> { ["code"] = "gallery.unknown_department" });
            }
            departmentId = parsed;
        }

        await using var stream = file!.OpenReadStream();
        var result = await handler.UploadAsync(stream, permission, departmentId, cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created(result.Value.Url, result.Value)
            : result.Error!.ToProblem();
    }

    private static async Task<IResult> Update(int id, UpdateGalleryItemCommand command, GalleryHandler handler, CancellationToken cancellationToken) =>
        SettingsApi.ToResponse(await handler.UpdateAsync(id, command, cancellationToken));

    private static async Task<IResult> Reorder(ReorderGalleryRequest request, GalleryHandler handler, CancellationToken cancellationToken) =>
        SettingsApi.ToResponse(await handler.ReorderAsync(request.Ids ?? [], cancellationToken));

    private static async Task<IResult> Delete(int id, GalleryHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.DeleteAsync(id, cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
    }
}

public sealed record ReorderGalleryRequest(int[]? Ids);
