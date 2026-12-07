using BarberBooking.Domain.Enums;

namespace BarberBooking.Domain.Entities;

/// <summary>A booked service for a customer with a staff member. Times are UTC.</summary>
public class Appointment
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public int StaffId { get; set; }
    public int CustomerId { get; set; }
    public int ServiceId { get; set; }

    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Booked;
    public BookingSource Source { get; set; }
    public decimal PriceAtBooking { get; set; }   // price frozen at booking time (EUR)

    /// <summary>Message from the customer at booking time, e.g. "first time, short on the sides".</summary>
    public string? Notes { get; set; }

    /// <summary>Random secret in the customer's cancel/reschedule link.</summary>
    public string ManageToken { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; }

    /// <summary>User who created / last changed the booking; null = the customer online (or a system job).</summary>
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedUtc { get; set; }

    /// <summary>Concurrency token; mapped to SQL Server rowversion in Infrastructure.</summary>
    public byte[] RowVersion { get; set; } = [];

    public Shop Shop { get; set; } = null!;
    public Staff Staff { get; set; } = null!;
    public Customer Customer { get; set; } = null!;
    public Service Service { get; set; } = null!;
}
