using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class UploadedImageConfiguration : IEntityTypeConfiguration<UploadedImage>
{
    public void Configure(EntityTypeBuilder<UploadedImage> builder)
    {
        builder.Property(i => i.Purpose).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.Folder).HasMaxLength(200).IsRequired();
        builder.HasIndex(i => i.Folder).IsUnique();
        builder.Property(i => i.Widths).HasMaxLength(100).IsRequired();
        builder.Property(i => i.FallbackExtension).HasMaxLength(4).IsRequired();
        builder.Property(i => i.CreatedBy).HasMaxLength(450);
        builder.HasIndex(i => new { i.ShopId, i.Purpose });

        // Deleting a shop removes its image rows (the files are removed by whoever deletes the shop).
        builder.HasOne(i => i.Shop).WithMany().HasForeignKey(i => i.ShopId).OnDelete(DeleteBehavior.Cascade);
    }
}
