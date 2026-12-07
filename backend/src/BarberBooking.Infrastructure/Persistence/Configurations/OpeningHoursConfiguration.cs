using BarberBooking.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberBooking.Infrastructure.Persistence.Configurations;

public class OpeningHoursConfiguration : IEntityTypeConfiguration<OpeningHours>
{
    public void Configure(EntityTypeBuilder<OpeningHours> builder)
    {
        // DayOfWeek is stored as int (Sunday = 0); TimeOnly maps to SQL Server "time".
        builder.HasIndex(o => new { o.ShopId, o.DayOfWeek });
    }
}
