using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class EmailMessageConfiguration : IEntityTypeConfiguration<EmailMessage>
{
    public void Configure(EntityTypeBuilder<EmailMessage> builder)
    {
        builder.Property(m => m.Kind).HasConversion<string>().HasMaxLength(40);
        builder.Property(m => m.IdempotencyKey).HasMaxLength(200).IsRequired();
        builder.Property(m => m.Language).HasMaxLength(5).IsRequired();
        builder.Property(m => m.ToAddress).HasMaxLength(256).IsRequired();
        builder.Property(m => m.ToName).HasMaxLength(150);
        builder.Property(m => m.Subject).HasMaxLength(300).IsRequired();
        builder.Property(m => m.AttachmentFileName).HasMaxLength(100);
        builder.Property(m => m.AttachmentContentType).HasMaxLength(100);
        builder.Property(m => m.LastError).HasMaxLength(2000);
        // HtmlBody, TextBody, ProtectedSecret: nvarchar(max); AttachmentContent: varbinary(max).

        // One email per event, whoever tries to queue it.
        builder.HasIndex(m => m.IdempotencyKey).IsUnique();

        // The sender's question "what is due?": only open rows are in this index, so it stays small while
        // the table grows with sent mail.
        builder.HasIndex(m => m.SendAfterUtc)
            .HasFilter("[SentUtc] IS NULL AND [GaveUpUtc] IS NULL")
            .HasDatabaseName("IX_EmailMessages_Due");

        // "Which emails went out about this appointment?" and the shop's recent mail.
        builder.HasIndex(m => m.AppointmentId).HasFilter("[AppointmentId] IS NOT NULL");
        builder.HasIndex(m => new { m.ShopId, m.CreatedUtc });

        // Deliberately no foreign keys (like AuditLog): a log of what was sent must outlive the rows it is about.
    }
}
