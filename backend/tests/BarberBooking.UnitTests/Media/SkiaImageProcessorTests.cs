using BarberBooking.Application.Media;
using BarberBooking.Infrastructure.Media;
using BarberBooking.Tests.Shared;
using SkiaSharp;

namespace BarberBooking.UnitTests.Media;

public class SkiaImageProcessorTests
{
    private static readonly int[] Widths = [480, 960, 1600];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<ProcessedImage> ProcessAsync(byte[] content, ImageFileType type)
    {
        using var processor = new SkiaImageProcessor();
        return await processor.ProcessAsync(content, type, Widths, 960, Ct);
    }

    private static IEnumerable<byte[]> AllFiles(ProcessedImage image) => image.WebP.Select(v => v.Content).Append(image.Fallback.Content);

    [Fact]
    public async Task Large_photo_gets_three_webp_widths_and_a_jpeg_fallback()
    {
        var result = await ProcessAsync(TestImages.Jpeg(2400, 1200), ImageFileType.Jpeg);

        Assert.Equal([480, 960, 1600], result.WebP.Select(v => v.Width));
        Assert.Equal([240, 480, 800], result.WebP.Select(v => v.Height));
        Assert.All(result.WebP, v => Assert.Equal(ImageFileType.WebP, ImageFileSniffer.Detect(v.Content)));
        Assert.Equal((1600, 800), (result.Width, result.Height));
        Assert.Equal("jpg", result.Fallback.Extension);
        Assert.Equal((960, 480), TestImages.SizeOf(result.Fallback.Content));
        Assert.False(result.HasTransparency);
    }

    [Fact]
    public async Task Small_image_is_never_upscaled()
    {
        var result = await ProcessAsync(TestImages.Png(700, 350), ImageFileType.Png);

        Assert.Equal([480, 700], result.WebP.Select(v => v.Width));
        Assert.Equal(700, result.Fallback.Width);
    }

    [Fact]
    public async Task Exif_orientation_is_applied_and_all_metadata_is_gone()
    {
        // Stored landscape 200 × 100 (red left, blue right) with "rotate 90° clockwise": upright it is portrait,
        // red on top.
        var phonePhoto = TestImages.JpegWithExif(200, 100, orientation: 6);
        Assert.True(TestImages.Contains(phonePhoto, TestImages.SecretNote));    // the test file really carries it

        var result = await ProcessAsync(phonePhoto, ImageFileType.Jpeg);

        var only = Assert.Single(result.WebP);
        Assert.Equal((100, 200), (only.Width, only.Height));
        AssertColour(SKColors.Red, TestImages.PixelAt(only.Content, 50, 20));
        AssertColour(SKColors.Blue, TestImages.PixelAt(only.Content, 50, 180));

        foreach (var file in AllFiles(result))
        {
            Assert.False(TestImages.Contains(file, TestImages.SecretNote));
            Assert.False(TestImages.Contains(file, "Exif"));
            Assert.False(TestImages.Contains(file, "EXIF"));
            Assert.False(TestImages.Contains(file, "XMP"));
            Assert.False(TestImages.Contains(file, "ICC"));
        }
        // And the clean file has no orientation left to apply.
        using var codec = SKCodec.Create(new MemoryStream(result.Fallback.Content));
        Assert.Equal(SKEncodedOrigin.TopLeft, codec.EncodedOrigin);
    }

    [Fact]
    public async Task Transparent_logo_keeps_its_transparency_and_gets_a_png_fallback()
    {
        var result = await ProcessAsync(TestImages.Png(400, 100, transparent: true), ImageFileType.Png);

        Assert.True(result.HasTransparency);
        Assert.Equal("png", result.Fallback.Extension);
        Assert.Equal(0, TestImages.PixelAt(result.WebP[^1].Content, 1, 1).Alpha);
        Assert.Equal(0, TestImages.PixelAt(result.Fallback.Content, 1, 1).Alpha);
    }

    [Fact]
    public async Task Opaque_png_gets_a_jpeg_fallback()
    {
        var result = await ProcessAsync(TestImages.Png(), ImageFileType.Png);
        Assert.False(result.HasTransparency);
        Assert.Equal("jpg", result.Fallback.Extension);
    }

    [Fact]
    public async Task Content_must_decode_as_the_format_it_starts_with()
    {
        var rejected = await Assert.ThrowsAsync<ImageRejectedException>(() => ProcessAsync(TestImages.Png(), ImageFileType.Jpeg));
        Assert.Equal("image.unreadable", rejected.Code);
    }

    [Fact]
    public async Task Broken_file_is_unreadable()
    {
        byte[] truncated = [.. TestImages.Jpeg()[..3], .. new byte[100]];
        var rejected = await Assert.ThrowsAsync<ImageRejectedException>(() => ProcessAsync(truncated, ImageFileType.Jpeg));
        Assert.Equal("image.unreadable", rejected.Code);
    }

    [Fact]
    public async Task Huge_dimensions_are_refused_before_decoding()
    {
        // 10 000 × 10 000 = 100 megapixels claimed in a header of a few bytes ("decompression bomb").
        var rejected = await Assert.ThrowsAsync<ImageRejectedException>(
            () => ProcessAsync(TestImages.PngHeaderOnly(10_000, 10_000), ImageFileType.Png));
        Assert.Equal("image.too_many_pixels", rejected.Code);
    }

    [Fact]
    public async Task Tiny_images_are_refused()
    {
        var rejected = await Assert.ThrowsAsync<ImageRejectedException>(() => ProcessAsync(TestImages.Png(8, 8), ImageFileType.Png));
        Assert.Equal("image.too_small", rejected.Code);
    }

    private static void AssertColour(SKColor expected, SKColor actual)
    {
        // Lossy encoding: close, not exact.
        Assert.InRange(Math.Abs(expected.Red - actual.Red), 0, 40);
        Assert.InRange(Math.Abs(expected.Green - actual.Green), 0, 40);
        Assert.InRange(Math.Abs(expected.Blue - actual.Blue), 0, 40);
    }
}
