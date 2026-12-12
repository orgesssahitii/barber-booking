using System.Globalization;
using System.Security.Cryptography;
using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Files;
using BarberBooking.Application.Settings;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BarberBooking.Application.Media;

public sealed record ImageVariantDto(string Url, int Width);

/// <summary>
/// A stored image for the dashboard and the website. Url = the largest WebP; Srcset = every WebP with its width
/// ("…/480.webp 480w, …"); FallbackUrl = JPEG/PNG for clients without WebP (some email programs).
/// </summary>
public sealed record UploadedImageDto(
    int Id,
    ImagePurpose Purpose,
    int Width,
    int Height,
    bool HasTransparency,
    string Url,
    string Srcset,
    IReadOnlyList<ImageVariantDto> Variants,
    string FallbackUrl,
    DateTime CreatedUtc);

/// <summary>Storage keys and public addresses of an uploaded image's files.</summary>
public sealed class MediaUrls(IFileStorage storage)
{
    public static IReadOnlyList<int> WidthsOf(UploadedImage image) =>
        image.Widths.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(w => int.Parse(w, CultureInfo.InvariantCulture)).ToList();

    public static string WebPKey(UploadedImage image, int width) => $"{image.Folder}/{width.ToString(CultureInfo.InvariantCulture)}.webp";

    public static string FallbackKey(UploadedImage image) => $"{image.Folder}/fallback.{image.FallbackExtension}";

    public static IEnumerable<string> AllKeys(UploadedImage image) =>
        WidthsOf(image).Select(w => WebPKey(image, w)).Append(FallbackKey(image));

    public UploadedImageDto Describe(UploadedImage image)
    {
        var variants = WidthsOf(image).Select(w => new ImageVariantDto(storage.PublicUrl(WebPKey(image, w)), w)).ToList();
        return new UploadedImageDto(
            image.Id, image.Purpose, image.Width, image.Height, image.HasTransparency,
            variants[^1].Url,
            string.Join(", ", variants.Select(v => $"{v.Url} {v.Width.ToString(CultureInfo.InvariantCulture)}w")),
            variants,
            storage.PublicUrl(FallbackKey(image)),
            image.CreatedUtc);
    }
}

/// <summary>
/// Accepts an image from the owner and stores clean copies (see <see cref="IImageProcessor"/>). Rules: at most
/// 10 MB; JPEG, PNG or WebP, recognised by the file's content; the processor must be able to decode it as that
/// format. The upload's file name is ignored: files get a random folder ("shops/{shop}/images/{32 hex}"),
/// so names never leak (a customer's name in "anna-before.jpg") and addresses cannot be guessed.
/// The row (with who uploaded it and when) is audited. Used by the logo/hero and gallery features, which then
/// point at the image by its id.
/// </summary>
public sealed class ImageUploads(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    ICurrentUser currentUser,
    IImageProcessor processor,
    IFileStorage storage,
    MediaUrls urls,
    TimeProvider clock,
    ILogger<ImageUploads> logger)
{
    public const long MaxBytes = 10 * 1024 * 1024;

    /// <summary>Phone (1x/2x), tablet/laptop, large screen. Never upscaled: a smaller image keeps its own width.</summary>
    public static readonly int[] Widths = [480, 960, 1600];

    public const int FallbackWidth = 960;

    public Task<Result<UploadedImageDto>> UploadAsync(ImagePurpose purpose, Stream content, CancellationToken cancellationToken = default) =>
        UploadAsync(purpose, content, attach: null, cancellationToken);

    /// <summary>
    /// <paramref name="attach"/> adds rows that use the new image (a gallery entry): they are saved in the same
    /// SaveChanges as the image, so an upload is never left without its use, nor a use without its image.
    /// </summary>
    public async Task<Result<UploadedImageDto>> UploadAsync(
        ImagePurpose purpose, Stream content, Action<UploadedImage>? attach, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(purpose))
            return SettingsChanges.FieldError("image.invalid_purpose", "purpose", "Unknown purpose.");

        var shopId = currentShop.RequiredShopId();
        var bytes = await ReadLimitedAsync(content, cancellationToken);
        if (bytes is null)
            return TooLarge();
        if (bytes.Length == 0)
            return SettingsChanges.FieldError("image.empty", "file", "The file is empty.");

        var type = ImageFileSniffer.Detect(bytes.AsSpan(0, Math.Min(bytes.Length, ImageFileSniffer.HeaderLength)));
        if (type is null)
            return SettingsChanges.FieldError("image.unsupported_type", "file", "Only JPEG, PNG or WebP images can be uploaded.");

        ProcessedImage processed;
        try
        {
            processed = await processor.ProcessAsync(bytes, type.Value, Widths, FallbackWidth, cancellationToken);
        }
        catch (ImageRejectedException rejected)
        {
            logger.LogInformation("Image upload refused: {Code}", rejected.Code);
            return SettingsChanges.FieldError(rejected.Code, "file", rejected.Message);
        }

        var image = new UploadedImage
        {
            ShopId = shopId,
            Purpose = purpose,
            Folder = $"shops/{shopId.ToString(CultureInfo.InvariantCulture)}/images/{RandomNumberGenerator.GetHexString(32, lowercase: true)}",
            Width = processed.Width,
            Height = processed.Height,
            Widths = string.Join(",", processed.WebP.Select(v => v.Width.ToString(CultureInfo.InvariantCulture))),
            FallbackExtension = processed.Fallback.Extension,
            HasTransparency = processed.HasTransparency,
            StoredBytes = processed.WebP.Sum(v => (long)v.Content.Length) + processed.Fallback.Content.Length,
            CreatedUtc = clock.GetUtcNow().UtcDateTime,
            CreatedBy = currentUser.UserId,
        };

        // Files first, then the row: a row never points at missing files. If anything fails, the files go again.
        var saved = new List<string>();
        try
        {
            foreach (var variant in processed.WebP)
            {
                var key = MediaUrls.WebPKey(image, variant.Width);
                await storage.SaveAsync(key, variant.Content, variant.ContentType, cancellationToken);
                saved.Add(key);
            }
            var fallbackKey = MediaUrls.FallbackKey(image);
            await storage.SaveAsync(fallbackKey, processed.Fallback.Content, processed.Fallback.ContentType, cancellationToken);
            saved.Add(fallbackKey);

            db.UploadedImages.Add(image);
            attach?.Invoke(image);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteKeysAsync(saved);
            throw;
        }

        return urls.Describe(image);
    }

    /// <summary>
    /// Throws away an upload that was not used (the owner chose "Discard" after the preview). An image that is
    /// shown somewhere is refused (409 image.in_use): it is removed through its own place instead.
    /// </summary>
    public async Task<Result<bool>> DiscardAsync(int imageId, CancellationToken cancellationToken = default)
    {
        var image = await db.UploadedImages.SingleOrDefaultAsync(i => i.Id == imageId, cancellationToken);
        if (image is null)
            return Error.NotFound("image.not_found", "Image not found.");
        if (!await db.UploadedImages.Where(i => i.Id == imageId).Unused(db).AnyAsync(cancellationToken))
            return Error.Conflict("image.in_use", "The image is in use; remove it where it is shown.");

        db.UploadedImages.Remove(image);
        await db.SaveChangesAsync(cancellationToken);
        await DeleteFilesAsync(image);
        return true;
    }

    /// <summary>
    /// Removes an image's files. Call after the row is deleted and saved: a failed file delete leaves an unused
    /// file behind (logged), never a broken image on the website.
    /// </summary>
    public Task DeleteFilesAsync(UploadedImage image) => DeleteKeysAsync(MediaUrls.AllKeys(image));

    private async Task DeleteKeysAsync(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not delete media file {Key}", key);
            }
        }
    }

    private static Error TooLarge() =>
        SettingsChanges.FieldError("image.too_large", "file", "The image is larger than 10 MB.");

    /// <summary>The whole file, or null when it is over the limit (stops reading there).</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
                return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}
