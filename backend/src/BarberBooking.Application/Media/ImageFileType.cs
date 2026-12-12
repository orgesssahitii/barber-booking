namespace BarberBooking.Application.Media;

public enum ImageFileType
{
    Jpeg,
    Png,
    WebP,
}

/// <summary>
/// Recognises an uploaded file by its first bytes ("magic numbers"), not by its name or the browser's
/// Content-Type: both are chosen by the sender and prove nothing. Only JPEG, PNG and WebP pass. SVG never does:
/// it is XML that can carry scripts. The image library then has to decode the file as that same format.
/// </summary>
public static class ImageFileSniffer
{
    /// <summary>Bytes needed to decide.</summary>
    public const int HeaderLength = 12;

    public static ImageFileType? Detect(ReadOnlySpan<byte> header)
    {
        // JPEG: FF D8 FF
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return ImageFileType.Jpeg;

        // PNG: 89 'P' 'N' 'G' CR LF 1A LF
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (header.StartsWith(png))
            return ImageFileType.Png;

        // WebP: "RIFF" <size> "WEBP"
        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
            return ImageFileType.WebP;

        return null;
    }
}
