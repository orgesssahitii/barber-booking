using BarberBooking.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BarberBooking.Application.Media;

/// <summary>
/// Deletes uploads that were never put to use (uploaded, previewed, then the page was closed without choosing
/// "Use" or "Discard") once they are older than <see cref="MinimumAge"/>, so photos nobody chose do not stay on
/// the server. Runs for all shops (a background job has no current shop): it reads with the tenant filter off,
/// one of the documented bypasses; every row it deletes still carries its own ShopId (and is audited).
/// </summary>
public sealed class UnusedImageCleanup(IApplicationDbContext db, ImageUploads uploads, TimeProvider clock, ILogger<UnusedImageCleanup> logger)
{
    public static readonly TimeSpan MinimumAge = TimeSpan.FromHours(24);

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime - MinimumAge;
        var unused = await db.UploadedImages.IgnoreQueryFilters([TenantFilter.Name])
            .Where(i => i.CreatedUtc < cutoff)
            .Unused(db)
            .OrderBy(i => i.Id)
            .Take(100)
            .ToListAsync(cancellationToken);
        if (unused.Count == 0)
            return 0;

        db.UploadedImages.RemoveRange(unused);
        await db.SaveChangesAsync(cancellationToken);
        foreach (var image in unused)
            await uploads.DeleteFilesAsync(image);

        logger.LogInformation("Deleted {Count} unused uploaded images", unused.Count);
        return unused.Count;
    }
}
