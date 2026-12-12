using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class GalleryImageConfiguration : IEntityTypeConfiguration<GalleryImage>
{
    public void Configure(EntityTypeBuilder<GalleryImage> builder)
    {
        builder.Property(g => g.Url).HasMaxLength(500);
        builder.Property(g => g.Caption).HasMaxLength(300);
        builder.Property(g => g.CaptionEn).HasMaxLength(300);
        builder.Property(g => g.CreatedBy).HasMaxLength(450);

        // Every row shows something: an upload or a static file.
        builder.ToTable(t => t.HasCheckConstraint("CK_GalleryImages_Source", "[Url] IS NOT NULL OR [UploadedImageId] IS NOT NULL"));

        // Optional department. ClientSetNull = NO ACTION in SQL (a second cascade path from Shop
        // would be rejected); EF nulls DepartmentId on tracked images when a department is deleted.
        builder.HasOne(g => g.Department).WithMany().HasForeignKey(g => g.DepartmentId)
            .OnDelete(DeleteBehavior.ClientSetNull);

        // One gallery entry per upload. No cascade (UploadedImages already cascade from Shop): the gallery code
        // deletes the entry and its image together.
        builder.HasOne(g => g.UploadedImage).WithMany().HasForeignKey(g => g.UploadedImageId)
            .OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(g => g.UploadedImageId).IsUnique().HasFilter("[UploadedImageId] IS NOT NULL");

        builder.HasIndex(g => new { g.ShopId, g.SortOrder });
    }
}
