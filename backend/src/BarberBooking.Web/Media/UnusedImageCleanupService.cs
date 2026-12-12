using BarberBooking.Application.Media;

namespace BarberBooking.Web.Media;

/// <summary>
/// Once an hour: deletes uploads that were never used and are older than a day (see UnusedImageCleanup).
/// Off with Media:CleanupUnusedImages = false (tests run it themselves).
/// </summary>
public sealed class UnusedImageCleanupService(IServiceScopeFactory scopes, ILogger<UnusedImageCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<UnusedImageCleanup>().RunAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Cleaning up unused images failed; trying again in an hour");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
