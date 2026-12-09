using BarberBooking.Domain.Enums;

namespace BarberBooking.Domain.Entities;

/// <summary>A person who works at the shop (barber, stylist, receptionist, owner).</summary>
public class Staff
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public StaffRole Role { get; set; } = StaffRole.Staff;
    public string Color { get; set; } = "#3B82F6";   // calendar colour (hex)
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// "Email me about new online bookings" (owners only, off by default): one short email per online booking,
    /// to the email of this person's login.
    /// </summary>
    public bool NotifyOfOnlineBookings { get; set; }

    /// <summary>The login of this person (Identity user id); null = no login (e.g. a stylist who never uses the dashboard).</summary>
    public int? UserId { get; set; }

    public Shop Shop { get; set; } = null!;

    // Many-to-many (EF skip navigations; join tables are generated)
    public ICollection<Department> Departments { get; set; } = new List<Department>();
    public ICollection<Service> Services { get; set; } = new List<Service>();

    public ICollection<WorkingHours> WorkingHours { get; set; } = new List<WorkingHours>();
    public ICollection<TimeOff> TimeOffs { get; set; } = new List<TimeOff>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
