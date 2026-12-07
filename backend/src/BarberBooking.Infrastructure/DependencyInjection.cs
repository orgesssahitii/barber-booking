using BarberBooking.Application.Common;
using BarberBooking.Infrastructure.Persistence;
using BarberBooking.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers everything Infrastructure provides (database now; email, file storage later).</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<BarberBookingDbContext>(options =>
            options
                .UseSqlServer(connectionString, sql => sql
                    .MigrationsAssembly(typeof(BarberBookingDbContext).Assembly.FullName)
                    // Queries that load several collections (e.g. departments -> services + staff) run as one
                    // SQL query per collection instead of one big JOIN whose rows multiply.
                    .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                // EF Core runs these after "dotnet ef database update" / Migrate() / EnsureCreated().
                .UseSeeding((context, _) => OlluriHairSeed.Seed(context))
                .UseAsyncSeeding((context, _, ct) => OlluriHairSeed.SeedAsync(context, ct)));

        // Use cases depend on the interface; it resolves to the same scoped DbContext instance.
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<BarberBookingDbContext>());
        services.AddScoped<IScheduleLock, SqlServerScheduleLock>();

        return services;
    }
}
