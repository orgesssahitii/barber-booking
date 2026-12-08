using BarberBooking.Domain.Entities;
using BarberBooking.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class StaffConfiguration : IEntityTypeConfiguration<Staff>
{
    public void Configure(EntityTypeBuilder<Staff> builder)
    {
        builder.Property(s => s.DisplayName).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Color).HasMaxLength(7).IsRequired();   // "#RRGGBB"

        // Many-to-many join tables. Both sides already cascade from Shop (Shop -> Staff and
        // Shop -> Department [-> Service]), so SQL Server would see two cascade paths into each
        // join table and reject it. The Staff side cascades in the DB; the other side is
        // ClientCascade (NO ACTION in SQL, EF removes the tracked join rows itself).
        builder.HasMany(s => s.Departments).WithMany(d => d.Staff)
            .UsingEntity<Dictionary<string, object>>(
                "StaffDepartments",
                r => r.HasOne<Department>().WithMany().HasForeignKey("DepartmentId").OnDelete(DeleteBehavior.ClientCascade),
                l => l.HasOne<Staff>().WithMany().HasForeignKey("StaffId").OnDelete(DeleteBehavior.Cascade));

        builder.HasMany(s => s.Services).WithMany(sv => sv.Staff)
            .UsingEntity<Dictionary<string, object>>(
                "StaffServices",
                r => r.HasOne<Service>().WithMany().HasForeignKey("ServiceId").OnDelete(DeleteBehavior.ClientCascade),
                l => l.HasOne<Staff>().WithMany().HasForeignKey("StaffId").OnDelete(DeleteBehavior.Cascade));

        // Optional login. One login = at most one staff member (unique; SQL Server filters out NULLs for
        // a unique index on a nullable column). Deleting the login keeps the staff member and its history.
        builder.HasOne<AppUser>().WithOne().HasForeignKey<Staff>(s => s.UserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(s => s.UserId).IsUnique();

        builder.HasMany(s => s.WorkingHours).WithOne(w => w.Staff).HasForeignKey(w => w.StaffId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.TimeOffs).WithOne(t => t.Staff).HasForeignKey(t => t.StaffId).OnDelete(DeleteBehavior.Cascade);
    }
}
