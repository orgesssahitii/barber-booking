using System.Text;
using BarberBooking.Application.Media;
using BarberBooking.Tests.Shared;

namespace BarberBooking.UnitTests.Media;

public class ImageFileSnifferTests
{
    [Fact]
    public void Recognises_the_three_formats_by_content()
    {
        Assert.Equal(ImageFileType.Jpeg, ImageFileSniffer.Detect(TestImages.Jpeg()));
        Assert.Equal(ImageFileType.Png, ImageFileSniffer.Detect(TestImages.Png()));
        Assert.Equal(ImageFileType.WebP, ImageFileSniffer.Detect(TestImages.WebP()));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("<?xml version=\"1.0\"?><svg/>")]
    [InlineData("GIF89a......")]
    [InlineData("%PDF-1.7 ....")]
    [InlineData("MZ executable")]
    [InlineData("RIFF....WAVEfmt ")]          // RIFF, but audio
    [InlineData("hello, this is text")]
    [InlineData("")]
    public void Refuses_everything_else(string content) =>
        Assert.Null(ImageFileSniffer.Detect(Encoding.ASCII.GetBytes(content)));

    [Fact]
    public void Refuses_heic_from_iphones()
    {
        // ....ftypheic: the iPhone's own format (iOS converts to JPEG when uploading through a browser).
        byte[] heic = [0, 0, 0, 24, .. "ftypheic"u8.ToArray(), 0, 0, 0, 0];
        Assert.Null(ImageFileSniffer.Detect(heic));
    }
}
