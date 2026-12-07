namespace BarberBooking.Domain.Entities;

/// <summary>A department of a shop, e.g. "Men" or "Women". Data, never hardcoded.</summary>
public class Department
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public string Name { get; set; } = string.Empty;          // Albanian, e.g. "Meshkuj"
    public string? NameEn { get; set; }                       // e.g. "Men"
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public Shop Shop { get; set; } = null!;
    public ICollection<Service> Services { get; set; } = new List<Service>();
    public ICollection<Staff> Staff { get; set; } = new List<Staff>();
}
