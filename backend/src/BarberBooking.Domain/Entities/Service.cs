namespace BarberBooking.Domain.Entities;

/// <summary>Something a customer can book. One list feeds both the website price list and booking.</summary>
public class Service
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    public string Name { get; set; } = string.Empty;          // Albanian (default language)
    public string? NameEn { get; set; }
    public string? Description { get; set; }                  // Albanian
    public string? DescriptionEn { get; set; }
    public int DurationMinutes { get; set; }
    public int BufferAfterMinutes { get; set; }
    public decimal Price { get; set; }            // EUR
    public bool ShowOnWebsite { get; set; } = true;
    public bool IsActive { get; set; } = true;

    public Department Department { get; set; } = null!;
    public ICollection<Staff> Staff { get; set; } = new List<Staff>();
}
