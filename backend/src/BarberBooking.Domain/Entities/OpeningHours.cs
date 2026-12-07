namespace BarberBooking.Domain.Entities;

/// <summary>When the shop is open on a given weekday (shop-local time).</summary>
public class OpeningHours
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly OpenTime { get; set; }
    public TimeOnly CloseTime { get; set; }

    public Shop Shop { get; set; } = null!;
}
