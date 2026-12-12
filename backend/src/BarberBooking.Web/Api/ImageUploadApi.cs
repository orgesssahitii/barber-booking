using BarberBooking.Application.Media;
using BarberBooking.Domain.Enums;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace BarberBooking.Web.Api;

/// <summary>
/// POST /api/staff/settings/images: multipart form with "file" and "purpose" (logo, logoMark, hero).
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
        var (form, file, problem) = await ReadUploadAsync(request, cancellationToken);
        if (problem is not null)
            return problem;

        // Names only ("Hero"), never numbers: "3" would otherwise parse as Gallery. Gallery photos go through
        // POST /settings/gallery, which needs the people-in-the-photo permission.
        var purposeText = form!["purpose"].ToString();
        if (!purposeText.All(char.IsAsciiLetter) || !Enum.TryParse<ImagePurpose>(purposeText, ignoreCase: true, out var purpose)
            || purpose == ImagePurpose.Gallery)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["purpose"] = ["Use logo, logoMark or hero (gallery photos: /settings/gallery)."] },
                extensions: new Dictionary<string, object?> { ["code"] = "image.invalid_purpose" });
        }

        await using var stream = file!.OpenReadStream();
        var result = await uploads.UploadAsync(purpose, stream, cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created(result.Value.Url, result.Value)
            : result.Error!.ToProblem();
    }

    /// <summary>
    /// Reads a multipart upload with the limits above: the form and its "file", or the answer to send
    /// (400 image.missing, 413 image.too_large).
    /// </summary>
    public static async Task<(IFormCollection? Form, IFormFile? File, IResult? Problem)> ReadUploadAsync(
        HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
            return (null, null, Missing());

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
            return (null, null, TooLarge());
        }
        catch (InvalidDataException)
        {
            return (null, null, TooLarge());   // multipart body over MultipartBodyLengthLimit
        }

        var file = form.Files.GetFile("file");
        if (file is null)
            return (form, null, Missing());
        if (file.Length > ImageUploads.MaxBytes)
            return (form, file, TooLarge());
        return (form, file, null);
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
