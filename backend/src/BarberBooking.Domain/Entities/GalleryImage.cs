namespace BarberBooking.Domain.Entities;

/// <summary>
/// A photo for the website gallery, optionally tied to a department. Either an image the owner uploaded
/// (<see cref="UploadedImageId"/>) or a static file (<see cref="Url"/>: the Development seed's placeholders).
/// </summary>
public class GalleryImage
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public int? DepartmentId { get; set; }
    /// <summary>A static file under wwwroot (placeholders); null for uploads.</summary>
    public string? Url { get; set; }
    public int? UploadedImageId { get; set; }
    public string? Caption { get; set; }                      // Albanian
    public string? CaptionEn { get; set; }
    public int SortOrder { get; set; }
    public bool IsPublished { get; set; } = true;

    public DateTime CreatedUtc { get; set; }
    /// <summary>Identity user id of the uploader (null for seed data).</summary>
    public string? CreatedBy { get; set; }
    /// <summary>
    /// When the uploader confirmed they have permission from the people shown in the photo (required for every
    /// upload; null only for seed placeholders, which show no one).
    /// </summary>
    public DateTime? PeoplePermissionConfirmedUtc { get; set; }

    public Shop Shop { get; set; } = null!;
    public Department? Department { get; set; }
    public UploadedImage? UploadedImage { get; set; }
}
