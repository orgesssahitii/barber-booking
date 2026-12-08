using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Infrastructure.Identity;
using BarberBooking.Infrastructure.Persistence;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Security;

/// <summary>"DevelopmentAccounts" section, set with dotnet user-secrets (never in appsettings / the repo).</summary>
public sealed class DevelopmentAccountOptions
{
    public const string Section = "DevelopmentAccounts";

    public string? OwnerEmail { get; set; }
    public string? OwnerPassword { get; set; }
}

/// <summary>
/// Gives the placeholder shop's owner (Arben) a login, so the dashboard can be used locally. Email and
/// password come from configuration (user secrets in Development). Only called in Development and Staging,
/// same as the placeholder seed; Production accounts are created by invitation.
/// The secrets are the source of truth: a changed password is applied on the next start and a lockout is cleared.
/// </summary>
public static class DevelopmentAccounts
{
    public static async Task EnsureDevelopmentOwnerAsync(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DevelopmentAccounts));
        var settings = app.Configuration.GetSection(DevelopmentAccountOptions.Section).Get<DevelopmentAccountOptions>();
        if (string.IsNullOrWhiteSpace(settings?.OwnerEmail) || string.IsNullOrEmpty(settings.OwnerPassword))
        {
            logger.LogWarning("No development owner login: set {Section}:OwnerEmail and {Section}:OwnerPassword with dotnet user-secrets",
                DevelopmentAccountOptions.Section, DevelopmentAccountOptions.Section);
            return;
        }

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var slug = scope.ServiceProvider.GetRequiredService<IOptions<SiteOptions>>().Value.ShopSlug;

            // No request here: name the shop, so the tenant-filtered Staff query below sees its rows.
            var shopId = await scope.ServiceProvider.GetRequiredService<ShopResolver>().UseShopAsync(slug, CancellationToken.None);
            var owner = shopId is null ? null : await db.Staff
                .Where(s => s.Role == StaffRole.Owner)
                .OrderBy(s => s.Id)
                .FirstOrDefaultAsync();
            if (owner is null)
            {
                logger.LogWarning("No development owner login: shop {Slug} has no owner yet (run dotnet ef database update)", slug);
                return;
            }

            var email = settings.OwnerEmail.Trim();
            var user = await users.FindByEmailAsync(email);
            if (user is null)
            {
                user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                var created = await users.CreateAsync(user, settings.OwnerPassword);
                if (!created.Succeeded)
                {
                    logger.LogError("Could not create the development owner login: {Errors}",
                        string.Join(" ", created.Errors.Select(e => e.Description)));
                    return;
                }
                logger.LogInformation("Created development owner login {UserId} for {Staff}", user.Id, owner.DisplayName);
            }
            else if (!await users.CheckPasswordAsync(user, settings.OwnerPassword))
            {
                var token = await users.GeneratePasswordResetTokenAsync(user);
                var reset = await users.ResetPasswordAsync(user, token, settings.OwnerPassword);
                if (!reset.Succeeded)
                {
                    logger.LogError("Could not update the development owner password: {Errors}",
                        string.Join(" ", reset.Errors.Select(e => e.Description)));
                    return;
                }
                logger.LogInformation("Development owner password updated from configuration");
            }

            await users.SetLockoutEndDateAsync(user, null);
            await users.ResetAccessFailedCountAsync(user);

            if (owner.UserId != user.Id)
            {
                owner.UserId = user.Id;
                await db.SaveChangesAsync();
                logger.LogInformation("Linked login {UserId} to staff member {Staff}", user.Id, owner.DisplayName);
            }
        }
        catch (Exception exception) when (exception is Microsoft.Data.SqlClient.SqlException or InvalidOperationException)
        {
            // E.g. the database is not created or migrated yet. The site still starts; log in after `dotnet ef database update`.
            logger.LogError(exception, "Could not ensure the development owner login");
        }
    }
}
