using BarberBooking.Application.Media;
using SkiaSharp;

namespace BarberBooking.Infrastructure.Media;

/// <summary>
/// Image processing with SkiaSharp (MIT licence; the native Skia library underneath is BSD-3): free for a
/// commercial product, no revenue limits. Every upload is decoded to plain pixels and written again, so nothing
/// from the original file survives except the picture: no EXIF (GPS position, camera serial, date), XMP, comments
/// or embedded colour profile (pixels are converted to sRGB and saved without a profile), and no hidden payload
/// appended to the file.
/// Limits: at most 50 megapixels and 2 images processed at the same time (a 50 MP image is ~200 MB of pixels).
/// JPEGs larger than needed are decoded at a reduced size straight away (the codec can scale by 1/2, 1/4, 1/8).
/// </summary>
public sealed class SkiaImageProcessor : IImageProcessor, IDisposable
{
    public const long MaxPixels = 50_000_000;
    public const int MinSide = 16;
    private const int WebPQuality = 82;
    private const int WebPQualityWithAlpha = 90;
    private const int JpegQuality = 85;

    private readonly SemaphoreSlim _slots = new(2);

    public async Task<ProcessedImage> ProcessAsync(byte[] content, ImageFileType type, IReadOnlyList<int> widths, int fallbackWidth,
        CancellationToken cancellationToken = default)
    {
        await _slots.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => Process(content, type, widths, fallbackWidth), cancellationToken);
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();

    private static ProcessedImage Process(byte[] content, ImageFileType type, IReadOnlyList<int> widths, int fallbackWidth)
    {
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data) ?? throw Unreadable();

        // The content must decode as the format its first bytes claim.
        var expected = type switch
        {
            ImageFileType.Jpeg => SKEncodedImageFormat.Jpeg,
            ImageFileType.Png => SKEncodedImageFormat.Png,
            _ => SKEncodedImageFormat.Webp,
        };
        if (codec.EncodedFormat != expected)
            throw Unreadable();

        var info = codec.Info;
        if (info.Width < MinSide || info.Height < MinSide)
            throw new ImageRejectedException("image.too_small", $"The image must be at least {MinSide} × {MinSide} pixels.");
        if ((long)info.Width * info.Height > MaxPixels)
            throw new ImageRejectedException("image.too_many_pixels", "The image has more than 50 megapixels.");

        var origin = codec.EncodedOrigin;
        var swapsSides = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var uprightWidth = swapsSides ? info.Height : info.Width;
        var largest = widths.Max();

        // Decode smaller when the codec supports it and the result is still at least as wide as the largest variant.
        var size = info.Size;
        if (uprightWidth > largest)
        {
            var scaled = codec.GetScaledDimensions((float)largest / uprightWidth);
            var scaledUpright = swapsSides ? scaled.Height : scaled.Width;
            if (scaledUpright >= largest && scaled.Width < info.Width)
                size = scaled;
        }

        var opaqueByHeader = info.AlphaType == SKAlphaType.Opaque;
        var decodeInfo = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888,
            opaqueByHeader ? SKAlphaType.Opaque : SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var decoded = SKBitmap.Decode(codec, decodeInfo) ?? throw Unreadable();
        using var upright = Orient(decoded, origin);

        var targets = widths.Where(w => w < upright.Width).Order().ToList();
        if (upright.Width <= largest)
            targets.Add(upright.Width);

        var hasTransparency = !opaqueByHeader && HasTransparentPixel(upright);

        var webp = new List<ImageVariant>();
        foreach (var width in targets)
        {
            using var resized = Resize(upright, width);
            webp.Add(new ImageVariant(resized.Width, resized.Height, "webp", "image/webp",
                Encode(resized, new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossy, hasTransparency ? WebPQualityWithAlpha : WebPQuality))));
        }

        using var fallbackBitmap = Resize(upright, Math.Min(fallbackWidth, upright.Width));
        var fallback = hasTransparency
            ? new ImageVariant(fallbackBitmap.Width, fallbackBitmap.Height, "png", "image/png",
                Encode(fallbackBitmap, new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 9)))
            : new ImageVariant(fallbackBitmap.Width, fallbackBitmap.Height, "jpg", "image/jpeg",
                Encode(fallbackBitmap, new SKJpegEncoderOptions(JpegQuality, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore)));

        var top = webp[^1];
        return new ProcessedImage(top.Width, top.Height, hasTransparency, webp, fallback);
    }

    private static ImageRejectedException Unreadable() =>
        new("image.unreadable", "The file could not be read as a JPEG, PNG or WebP image.");

    /// <summary>
    /// Turns the pixels the way the camera's EXIF orientation says (phones store portrait photos sideways plus a
    /// "rotate 90°" note). Afterwards the note is no longer needed, and the re-encoded file does not carry it.
    /// </summary>
    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        int w = source.Width, h = source.Height;
        var swaps = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var target = new SKBitmap(new SKImageInfo(swaps ? h : w, swaps ? w : h, source.ColorType, source.AlphaType, source.ColorSpace));
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Translate(w, 0); canvas.Scale(-1, 1); break;                          // mirrored
            case SKEncodedOrigin.BottomRight: canvas.Translate(w, h); canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Translate(0, h); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;                        // transposed
            case SKEncodedOrigin.RightTop: canvas.Translate(h, 0); canvas.RotateDegrees(90); break;                    // 90° clockwise
            case SKEncodedOrigin.RightBottom: canvas.Translate(h, w); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, w); canvas.RotateDegrees(270); break;                 // 90° anticlockwise
        }
        canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));   // whole-pixel moves only
        canvas.Flush();
        return target;
    }

    /// <summary>Smaller copy with mipmaps (no aliasing on big reductions), height in proportion.</summary>
    private static SKBitmap Resize(SKBitmap source, int width)
    {
        var height = Math.Max(1, (int)Math.Round((double)source.Height * width / source.Width));
        var target = new SKBitmap(new SKImageInfo(width, height, source.ColorType, source.AlphaType, source.ColorSpace));
        using var image = SKImage.FromBitmap(source);
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        canvas.Flush();
        return target;
    }

    private static bool HasTransparentPixel(SKBitmap bitmap)
    {
        var pixels = bitmap.GetPixelSpan();
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 255)
                return true;
        }
        return false;
    }

    // The pixels are sRGB; encoding them as "no colour space" writes no ICC profile (one less piece of metadata).
    private static byte[] Encode(SKBitmap bitmap, Func<SKPixmap, SKData?> encode)
    {
        using var pixels = bitmap.PeekPixels();
        using var withoutProfile = pixels.WithColorSpace(null!);
        using var encoded = encode(withoutProfile) ?? throw Unreadable();
        return encoded.ToArray();
    }

    private static byte[] Encode(SKBitmap bitmap, SKWebpEncoderOptions options) => Encode(bitmap, p => p.Encode(options));

    private static byte[] Encode(SKBitmap bitmap, SKPngEncoderOptions options) => Encode(bitmap, p => p.Encode(options));

    private static byte[] Encode(SKBitmap bitmap, SKJpegEncoderOptions options) => Encode(bitmap, p => p.Encode(options));
}
