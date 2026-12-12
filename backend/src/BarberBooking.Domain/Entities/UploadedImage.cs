using BarberBooking.Domain.Enums;

namespace BarberBooking.Domain.Entities;

/// <summary>
/// An image the owner uploaded, after processing: re-encoded WebP files at a few widths plus one JPEG/PNG
/// fallback, all under one storage folder with a random name. The uploaded file itself is never kept
/// (no original name, no metadata). Width/Height = the largest stored variant (for width/height attributes).
/// </summary>
public class UploadedImage
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public ImagePurpose Purpose { get; set; }

    /// <summary>Storage folder, e.g. "shops/1/images/3f2a…" (random, never derived from the file name).</summary>
    public string Folder { get; set; } = string.Empty;

    public int Width { get; set; }
    public int Height { get; set; }

    /// <summary>The WebP widths stored, ascending, comma-separated: "480,960,1600".</summary>
    public string Widths { get; set; } = string.Empty;

    /// <summary>"jpg" (opaque images) or "png" (images with transparency, e.g. logos).</summary>
    public string FallbackExtension { get; set; } = "jpg";

    public bool HasTransparency { get; set; }

    /// <summary>All stored files together, in bytes.</summary>
    public long StoredBytes { get; set; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>The Identity user id of the uploader.</summary>
    public string? CreatedBy { get; set; }

    public Shop Shop { get; set; } = null!;
}
