namespace BarberBooking.Domain.Entities;

/// <summary>A block when a staff member is unavailable (holiday, sick day, break). Stored in UTC.</summary>
public class TimeOff
{
    public int Id { get; set; }
    public int StaffId { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public string? Reason { get; set; }

    public Staff Staff { get; set; } = null!;
}
