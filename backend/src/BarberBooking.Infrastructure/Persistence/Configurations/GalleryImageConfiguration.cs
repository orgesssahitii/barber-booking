using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class GalleryImageConfiguration : IEntityTypeConfiguration<GalleryImage>
{
    public void Configure(EntityTypeBuilder<GalleryImage> builder)
    {
        builder.Property(g => g.Url).HasMaxLength(500).IsRequired();
        builder.Property(g => g.Caption).HasMaxLength(300);
        builder.Property(g => g.CaptionEn).HasMaxLength(300);

        // Optional department. ClientSetNull = NO ACTION in SQL (a second cascade path from Shop
        // would be rejected); EF nulls DepartmentId on tracked images when a department is deleted.
        builder.HasOne(g => g.Department).WithMany().HasForeignKey(g => g.DepartmentId)
            .OnDelete(DeleteBehavior.ClientSetNull);
    }
}
