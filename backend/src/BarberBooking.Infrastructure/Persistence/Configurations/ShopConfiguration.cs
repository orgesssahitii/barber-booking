using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class ShopConfiguration : IEntityTypeConfiguration<Shop>
{
    public void Configure(EntityTypeBuilder<Shop> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Slug).HasMaxLength(100).IsRequired();
        builder.HasIndex(s => s.Slug).IsUnique();                // used in URLs, must be unique
        builder.Property(s => s.TimeZone).HasMaxLength(64).IsRequired();
        builder.Property(s => s.Phone).HasMaxLength(30);
        builder.Property(s => s.Email).HasMaxLength(256);
        builder.Property(s => s.Address).HasMaxLength(300);
        builder.Property(s => s.DescriptionSq).HasMaxLength(2000);
        builder.Property(s => s.DescriptionEn).HasMaxLength(2000);
        builder.Property(s => s.InstagramUrl).HasMaxLength(500);
        builder.Property(s => s.FacebookUrl).HasMaxLength(500);
        builder.Property(s => s.TikTokUrl).HasMaxLength(500);
        builder.Property(s => s.HeroImageUrl).HasMaxLength(500);

        // The owner's logo / icon / hero. No cascade (one path from Shop to UploadedImages already cascades):
        // an image row is deleted by the code that replaces or removes it, after clearing the reference.
        builder.HasOne(s => s.LogoImage).WithMany().HasForeignKey(s => s.LogoImageId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasOne(s => s.LogoMarkImage).WithMany().HasForeignKey(s => s.LogoMarkImageId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasOne(s => s.HeroImage).WithMany().HasForeignKey(s => s.HeroImageId).OnDelete(DeleteBehavior.ClientSetNull);

        // Deleting a shop removes its own configuration data (but see Appointment: history is protected).
        builder.HasMany(s => s.Departments).WithOne(d => d.Shop).HasForeignKey(d => d.ShopId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.OpeningHours).WithOne(o => o.Shop).HasForeignKey(o => o.ShopId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.Staff).WithOne(st => st.Shop).HasForeignKey(st => st.ShopId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.Customers).WithOne(c => c.Shop).HasForeignKey(c => c.ShopId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.GalleryImages).WithOne(g => g.Shop).HasForeignKey(g => g.ShopId).OnDelete(DeleteBehavior.Cascade);
    }
}
