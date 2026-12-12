using BarberBooking.Application.Media;
using BarberBooking.Domain.Enums;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace BarberBooking.Web.Api;

/// <summary>
/// POST /api/staff/settings/images: multipart form with "file" and "purpose" (logo, logoMark, hero, gallery).
/// Mapped in the settings group, so: logged in, Owner (CanManageSettings), antiforgery header. On top: the
/// "uploads" rate limit and a request size limit just above 10 MB, so a bigger body is cut off while it is
/// still arriving instead of being read into memory. The form is read here by hand (no IFormFile binding),
/// which keeps the limits in one place. Answers 201 with the stored image; the logo/hero/gallery endpoints then
/// use its id.
/// </summary>
public static class ImageUploadApi
{
    /// <summary>The file plus the multipart framing and the purpose field.</summary>
    public const long MaxRequestBytes = ImageUploads.MaxBytes + 64 * 1024;

    public static RouteGroupBuilder MapImageUploads(this RouteGroupBuilder settings)
    {
        settings.MapPost("/images", Upload)
            .WithName("UploadImage")
            .WithSummary("Upload a JPEG, PNG or WebP image (max 10 MB). It is re-encoded without metadata at a few widths.")
            .RequireRateLimiting(PublicRateLimits.Uploads)
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<UploadedImageDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);
        return settings;
    }

    private static async Task<IResult> Upload(HttpRequest request, ImageUploads uploads, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
            return Missing();

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(new FormOptions
            {
                MultipartBodyLengthLimit = MaxRequestBytes,
                ValueCountLimit = 10,
            }, cancellationToken);
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TooLarge();
        }
        catch (InvalidDataException)
        {
            return TooLarge();   // multipart body over MultipartBodyLengthLimit
        }

        var file = form.Files.GetFile("file");
        if (file is null)
            return Missing();
        // Names only ("Gallery"), never numbers: "3" would otherwise parse as Gallery.
        var purposeText = form["purpose"].ToString();
        if (!purposeText.All(char.IsAsciiLetter) || !Enum.TryParse<ImagePurpose>(purposeText, ignoreCase: true, out var purpose))
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["purpose"] = ["Use logo, logoMark, hero or gallery."] },
                extensions: new Dictionary<string, object?> { ["code"] = "image.invalid_purpose" });
        }
        if (file.Length > ImageUploads.MaxBytes)
            return TooLarge();

        await using var stream = file.OpenReadStream();
        var result = await uploads.UploadAsync(purpose, stream, cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created(result.Value.Url, result.Value)
            : result.Error!.ToProblem();
    }

    private static IResult Missing() => TypedResults.ValidationProblem(
        new Dictionary<string, string[]> { ["file"] = ["Choose an image file."] },
        extensions: new Dictionary<string, object?> { ["code"] = "image.missing" });

    private static IResult TooLarge() => TypedResults.Problem(
        statusCode: StatusCodes.Status413PayloadTooLarge,
        title: "Too large",
        detail: "The image is larger than 10 MB.",
        extensions: new Dictionary<string, object?> { ["code"] = "image.too_large" });
}
