using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Application.Common.Files;
using BarberBooking.Application.Media;
using BarberBooking.Infrastructure.Email;
using BarberBooking.Infrastructure.Media;
using BarberBooking.Infrastructure.Persistence;
using BarberBooking.Infrastructure.Persistence.Auditing;
using BarberBooking.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers everything Infrastructure provides (database now; email, file storage later).
    /// <paramref name="seedPlaceholderData"/>: run the Olluri Hair placeholder seed on migrate. Only for
    /// Development and Staging; never in Production, where real data is entered by the shop.
    /// Needs <see cref="ICurrentUser"/> (audit trail) and <see cref="ICurrentShop"/> (tenant query filters) registrations.
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, string connectionString, bool seedPlaceholderData)
    {
        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<BarberBookingDbContext>((serviceProvider, options) =>
        {
            options
                .UseSqlServer(connectionString, sql => sql
                    .MigrationsAssembly(typeof(BarberBookingDbContext).Assembly.FullName)
                    // Queries that load several collections (e.g. departments -> services + staff) run as one
                    // SQL query per collection instead of one big JOIN whose rows multiply.
                    .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .AddInterceptors(serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>());

            if (seedPlaceholderData)
            {
                // EF Core runs these after "dotnet ef database update" / Migrate() / EnsureCreated().
                options
                    .UseSeeding((context, _) => OlluriHairSeed.Seed(context))
                    .UseAsyncSeeding((context, _, ct) => OlluriHairSeed.SeedAsync(context, ct));
            }
        });

        // Use cases depend on the interface; it resolves to the same scoped DbContext instance.
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<BarberBookingDbContext>());
        services.AddScoped<IScheduleLock, SqlServerScheduleLock>();

        return services;
    }

    /// <summary>
    /// Outgoing email: SMTP sender, outbox processor and (when Email:SendingEnabled) the background service
    /// that runs it. Needs an IEmailOutbox registration (Web, where the templates live) for writing emails.
    /// </summary>
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(EmailOptions.Section);
        services.Configure<EmailOptions>(section);

        services.AddDataProtection();
        services.AddSingleton<EmailSecretProtector>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<EmailOutboxProcessor>();

        if (section.GetValue(nameof(EmailOptions.SendingEnabled), defaultValue: true))
            services.AddHostedService<EmailOutboxService>();

        return services;
    }

    /// <summary>
    /// Uploaded images: SkiaSharp processing + local disk storage ("Media" section). For Azure Blob Storage in
    /// Phase 4, register another IFileStorage here; nothing else changes.
    /// </summary>
    public static IServiceCollection AddMedia(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MediaOptions>(configuration.GetSection(MediaOptions.Section));
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddSingleton<LocalFileStorage>();
        services.AddSingleton<IFileStorage>(sp => sp.GetRequiredService<LocalFileStorage>());
        return services;
    }
}
