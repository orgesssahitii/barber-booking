using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.Property(a => a.PriceAtBooking).HasPrecision(10, 2);
        builder.Property(a => a.Notes).HasMaxLength(500);
        // Identity user ids are nvarchar(450).
        builder.Property(a => a.CreatedBy).HasMaxLength(450);
        builder.Property(a => a.UpdatedBy).HasMaxLength(450);
        builder.Property(a => a.ManageToken).HasMaxLength(64).IsRequired();
        builder.HasIndex(a => a.ManageToken).IsUnique();

        // SQL Server rowversion: changes on every update, EF uses it for optimistic concurrency.
        builder.Property(a => a.RowVersion).IsRowVersion();

        // Slot finding / calendar: "appointments of staff X between A and B".
        builder.HasIndex(a => new { a.StaffId, a.StartUtc });

        // Appointments are history: never cascade-delete them. Restrict on every FK also avoids
        // SQL Server's multiple-cascade-paths error (Appointment is reachable from Shop via
        // Staff, Customer, Service and directly).
        builder.HasOne(a => a.Shop).WithMany().HasForeignKey(a => a.ShopId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Staff).WithMany(s => s.Appointments).HasForeignKey(a => a.StaffId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Customer).WithMany(c => c.Appointments).HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Service).WithMany().HasForeignKey(a => a.ServiceId).OnDelete(DeleteBehavior.Restrict);
    }
}
