using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace BarberBooking.Tests.Shared;

/// <summary>
/// Small images made in the test itself (no binary files in the repository): left half red, right half blue,
/// so a test can see where the pixels went after rotating.
/// </summary>
public static class TestImages
{
    /// <summary>Text the tests hide in EXIF; it must never come out of the processing.</summary>
    public const string SecretNote = "SECRET-CAMERA-NOTE-0042";

    public static byte[] Jpeg(int width = 200, int height = 100) => Encode(width, height, SKEncodedImageFormat.Jpeg, transparent: false);

    public static byte[] Png(int width = 200, int height = 100, bool transparent = false) =>
        Encode(width, height, SKEncodedImageFormat.Png, transparent);

    public static byte[] WebP(int width = 200, int height = 100) => Encode(width, height, SKEncodedImageFormat.Webp, transparent: false);

    private static byte[] Encode(int width, int height, SKEncodedImageFormat format, bool transparent)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(transparent ? SKColors.Transparent : SKColors.White);
            using var red = new SKPaint { Color = SKColors.Red };
            using var blue = new SKPaint { Color = SKColors.Blue };
            var inset = transparent ? width / 10f : 0;
            canvas.DrawRect(inset, inset, width / 2f - inset, height - 2 * inset, red);
            canvas.DrawRect(width / 2f, inset, width / 2f - inset, height - 2 * inset, blue);
        }
        using var data = bitmap.Encode(format, 90);
        return data.ToArray();
    }

    /// <summary>
    /// A JPEG as a phone writes it: an EXIF block with an orientation ("rotate 90° clockwise to view"), a free
    /// text and a GPS latitude. Built by hand (big-endian TIFF inside an APP1 segment right after the start marker).
    /// </summary>
    public static byte[] JpegWithExif(int width = 200, int height = 100, ushort orientation = 6)
    {
        var jpeg = Jpeg(width, height);
        var tiff = new byte[130];
        var span = tiff.AsSpan();
        "MM"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt16BigEndian(span[2..], 42);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], 8);                 // IFD0 at 8

        BinaryPrimitives.WriteUInt16BigEndian(span[8..], 3);                 // 3 entries, sorted by tag
        Entry(span[10..], 0x010E, 2, (uint)(SecretNote.Length + 1), 50);     // ImageDescription -> 50
        Entry(span[22..], 0x0112, 3, 1, (uint)orientation << 16);           // Orientation (SHORT, left-aligned)
        Entry(span[34..], 0x8825, 4, 1, 76);                                 // GPS IFD -> 76
        BinaryPrimitives.WriteUInt32BigEndian(span[46..], 0);                // no next IFD
        Encoding.ASCII.GetBytes(SecretNote).CopyTo(span[50..]);

        BinaryPrimitives.WriteUInt16BigEndian(span[76..], 2);                // GPS IFD: 2 entries
        Entry(span[78..], 0x0001, 2, 2, (uint)'N' << 24);                    // GPSLatitudeRef "N"
        Entry(span[90..], 0x0002, 5, 3, 106);                                // GPSLatitude -> 106 (3 rationals)
        BinaryPrimitives.WriteUInt32BigEndian(span[102..], 0);
        uint[] latitude = [42, 1, 39, 1, 4600, 100];                         // 42° 39' 46.00"
        for (var i = 0; i < latitude.Length; i++)
            BinaryPrimitives.WriteUInt32BigEndian(span[(106 + i * 4)..], latitude[i]);

        var app1 = new List<byte> { 0xFF, 0xE1 };
        var length = (ushort)(2 + 6 + tiff.Length);
        app1.Add((byte)(length >> 8));
        app1.Add((byte)length);
        app1.AddRange("Exif\0\0"u8.ToArray());
        app1.AddRange(tiff);

        return [.. jpeg[..2], .. app1, .. jpeg[2..]];

        static void Entry(Span<byte> at, ushort tag, ushort type, uint count, uint value)
        {
            BinaryPrimitives.WriteUInt16BigEndian(at, tag);
            BinaryPrimitives.WriteUInt16BigEndian(at[2..], type);
            BinaryPrimitives.WriteUInt32BigEndian(at[4..], count);
            BinaryPrimitives.WriteUInt32BigEndian(at[8..], value);
        }
    }

    /// <summary>
    /// Only a PNG header saying "{width} × {height}" (plus the end chunk): enough for a decoder to read the size,
    /// so the pixel limit can be tested without making a huge image.
    /// </summary>
    public static byte[] PngHeaderOnly(int width, int height)
    {
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8;                                                         // bit depth
        ihdr[9] = 2;                                                         // RGB
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        // A tiny (empty) compressed data chunk: decoders only read the header up to here before deciding.
        byte[] idat = [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01];
        return [.. signature, .. Chunk("IHDR", ihdr), .. Chunk("IDAT", idat), .. Chunk("IEND", [])];
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        typeBytes.CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc32([.. typeBytes, .. data]));
        return chunk;
    }

    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>The colour at a point of an encoded image.</summary>
    public static SKColor PixelAt(byte[] encoded, int x, int y)
    {
        using var bitmap = SKBitmap.Decode(encoded);
        return bitmap.GetPixel(x, y);
    }

    public static (int Width, int Height) SizeOf(byte[] encoded)
    {
        using var codec = SKCodec.Create(new MemoryStream(encoded));
        return (codec.Info.Width, codec.Info.Height);
    }

    public static bool Contains(byte[] haystack, string text) =>
        haystack.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0;
}
