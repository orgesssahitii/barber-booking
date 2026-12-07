using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Common;

/// <summary>
/// The database as the use cases see it. Implemented by BarberBookingDbContext in Infrastructure,
/// so Application never references SQL Server, connection strings or migrations.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Shop> Shops { get; }
    DbSet<Department> Departments { get; }
    DbSet<OpeningHours> OpeningHours { get; }
    DbSet<Staff> Staff { get; }
    DbSet<WorkingHours> WorkingHours { get; }
    DbSet<TimeOff> TimeOffs { get; }
    DbSet<Service> Services { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Appointment> Appointments { get; }
    DbSet<GalleryImage> GalleryImages { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
