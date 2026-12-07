namespace BarberBooking.Domain.Entities;

/// <summary>A working shift for a staff member (shop-local time). Several rows per day = split shift.</summary>
public class WorkingHours
{
    public int Id { get; set; }
    public int StaffId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }

    public Staff Staff { get; set; } = null!;
}
