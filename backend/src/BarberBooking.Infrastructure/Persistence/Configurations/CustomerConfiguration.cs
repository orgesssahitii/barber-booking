using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(150).IsRequired();
        builder.Property(c => c.Phone).HasMaxLength(30).IsRequired();
        builder.Property(c => c.Email).HasMaxLength(256);
        builder.Property(c => c.Notes).HasMaxLength(1000);
        // Existing customers get Albanian, the shop's default language.
        builder.Property(c => c.PreferredLanguage).HasMaxLength(5).IsRequired().HasDefaultValue("sq");

        // A customer is identified per shop by phone number (no customer accounts).
        builder.HasIndex(c => new { c.ShopId, c.Phone }).IsUnique();
    }
}
