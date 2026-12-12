namespace BarberBooking.Domain.Entities;

/// <summary>A salon (tenant). Every tenant-owned row points back here via ShopId.</summary>
public class Shop
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;              // e.g. "olluri-hair"
    public string TimeZone { get; set; } = "Europe/Belgrade";     // IANA id used to convert UTC <-> local
    public int SlotIntervalMinutes { get; set; } = 15;

    /// <summary>Customers can cancel or reschedule online until this many hours before the start.</summary>
    public int CancellationCutoffHours { get; set; } = 2;

    /// <summary>Customers get a reminder email this many hours before the appointment. 0 = no reminders.</summary>
    public int ReminderHours { get; set; } = 24;

    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? DescriptionSq { get; set; }
    public string? DescriptionEn { get; set; }
    public string? InstagramUrl { get; set; }
    public string? FacebookUrl { get; set; }
    public string? TikTokUrl { get; set; }
    /// <summary>Placeholder hero (a static file, Development seed). An uploaded <see cref="HeroImage"/> wins.</summary>
    public string? HeroImageUrl { get; set; }

    // Images uploaded by the owner (null = the default brand files / placeholder hero).
    public int? LogoImageId { get; set; }
    public int? LogoMarkImageId { get; set; }
    public int? HeroImageId { get; set; }
    public UploadedImage? LogoImage { get; set; }
    public UploadedImage? LogoMarkImage { get; set; }
    public UploadedImage? HeroImage { get; set; }

    public ICollection<Department> Departments { get; set; } = new List<Department>();
    public ICollection<OpeningHours> OpeningHours { get; set; } = new List<OpeningHours>();
    public ICollection<Staff> Staff { get; set; } = new List<Staff>();
    public ICollection<Customer> Customers { get; set; } = new List<Customer>();
    public ICollection<GalleryImage> GalleryImages { get; set; } = new List<GalleryImage>();
}
