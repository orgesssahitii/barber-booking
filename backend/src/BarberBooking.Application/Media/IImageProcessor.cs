namespace BarberBooking.Application.Media;

/// <summary>One stored file of a processed image.</summary>
public sealed record ImageVariant(int Width, int Height, string Extension, string ContentType, byte[] Content);

/// <summary>
/// The result of processing: WebP files at the requested widths (never wider than the image itself) and one
/// fallback (JPEG, or PNG when the image has transparency). Width/Height = the largest WebP.
/// </summary>
public sealed record ProcessedImage(int Width, int Height, bool HasTransparency, IReadOnlyList<ImageVariant> WebP, ImageVariant Fallback);

/// <summary>Thrown for a file that is not an acceptable image. Code = the API error code ("image.unreadable").</summary>
public sealed class ImageRejectedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// Decodes an uploaded image and writes clean copies: turned upright (EXIF orientation applied), every piece of
/// metadata dropped (EXIF incl. GPS position and camera serial, XMP, comments, colour profiles: the pixels are
/// converted to sRGB first), resized, re-encoded. Implemented in Infrastructure (SkiaSharp).
/// </summary>
public interface IImageProcessor
{
    Task<ProcessedImage> ProcessAsync(byte[] content, ImageFileType type, IReadOnlyList<int> widths, int fallbackWidth,
        CancellationToken cancellationToken = default);
}
