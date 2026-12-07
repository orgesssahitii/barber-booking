namespace BarberBooking.Domain.Entities;

/// <summary>A photo for the website gallery, optionally tied to a department.</summary>
public class GalleryImage
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public int? DepartmentId { get; set; }
    public string Url { get; set; } = string.Empty;
    public string? Caption { get; set; }                      // Albanian
    public string? CaptionEn { get; set; }
    public int SortOrder { get; set; }
    public bool IsPublished { get; set; } = true;

    public Shop Shop { get; set; } = null!;
    public Department? Department { get; set; }
}
