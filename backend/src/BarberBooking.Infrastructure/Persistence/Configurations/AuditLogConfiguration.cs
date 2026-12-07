using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.Property(a => a.EntityName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.EntityId).HasMaxLength(64).IsRequired();
        builder.Property(a => a.Action).HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.UserId).HasMaxLength(450);
        // OldValues / NewValues: nvarchar(max) JSON.

        // "History of this appointment" and "what changed in this shop recently".
        builder.HasIndex(a => new { a.ShopId, a.EntityName, a.EntityId });
        builder.HasIndex(a => new { a.ShopId, a.TimestampUtc });

        // Deliberately no foreign keys: the audit trail must outlive the rows it describes.
    }
}
