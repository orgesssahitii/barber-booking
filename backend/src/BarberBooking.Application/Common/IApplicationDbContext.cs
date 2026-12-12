using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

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
    DbSet<StaffInvitation> StaffInvitations { get; }
    DbSet<UploadedImage> UploadedImages { get; }

    /// <summary>The email outbox. Add rows through IEmailOutbox (it renders them), not directly.</summary>
    DbSet<EmailMessage> EmailMessages { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Change-tracking details of an entity, e.g. to set the RowVersion the client last saw.</summary>
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;
}
