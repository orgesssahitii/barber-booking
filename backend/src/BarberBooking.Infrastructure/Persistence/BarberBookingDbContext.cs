using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Infrastructure.Persistence;

public class BarberBookingDbContext(DbContextOptions<BarberBookingDbContext> options) : DbContext(options), IApplicationDbContext
{
    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();
    public DbSet<TimeOff> TimeOffs => Set<TimeOff>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<GalleryImage> GalleryImages => Set<GalleryImage>();

    /// <summary>Written by AuditSaveChangesInterceptor only; not part of IApplicationDbContext.</summary>
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration<T> in this assembly (Persistence/Configurations).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BarberBookingDbContext).Assembly);
    }
}
