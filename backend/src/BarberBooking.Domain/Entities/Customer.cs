namespace BarberBooking.Domain.Entities;

/// <summary>A client of the shop. No login; identified per shop by phone number.</summary>
public class Customer
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public int NoShowCount { get; set; }

    public Shop Shop { get; set; } = null!;
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
