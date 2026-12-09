using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class StaffInvitationConfiguration : IEntityTypeConfiguration<StaffInvitation>
{
    public void Configure(EntityTypeBuilder<StaffInvitation> builder)
    {
        builder.Property(i => i.TokenHash).HasMaxLength(32).IsFixedLength().IsRequired();
        builder.Property(i => i.CreatedBy).HasMaxLength(450);
        builder.Property(i => i.Purpose).HasConversion<string>().HasMaxLength(20);

        // Part of the UPDATE's WHERE clause, so a link can only be used once even by two requests at the same moment.
        builder.Property(i => i.AcceptedUtc).IsConcurrencyToken();

        // The link is looked up by its hash.
        builder.HasIndex(i => i.TokenHash).IsUnique();

        // Staff -> invitations cascades; the shop is reached through the staff member (no second cascade path).
        builder.HasOne(i => i.Staff).WithMany().HasForeignKey(i => i.StaffId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Shop>().WithMany().HasForeignKey(i => i.ShopId).OnDelete(DeleteBehavior.NoAction);
    }
}
