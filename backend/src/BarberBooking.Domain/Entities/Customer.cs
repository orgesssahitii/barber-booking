namespace BarberBooking.Domain.Entities;

/// <summary>
/// A client of the shop. No login; identified per shop by phone number. A walk-in added without a phone has
/// Phone = null and is never matched with anyone (each such booking is a customer of its own).
/// </summary>
public class Customer
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public int NoShowCount { get; set; }

    /// <summary>
    /// "sq" or "en": the language of the customer's last online booking. Emails written later (reminders,
    /// changes made by staff) use it, so they arrive in the language the customer chose.
    /// </summary>
    public string PreferredLanguage { get; set; } = "sq";

    public Shop Shop { get; set; } = null!;
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
