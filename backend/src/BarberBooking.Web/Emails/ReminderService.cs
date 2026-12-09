using BarberBooking.Application.Emails;
using BarberBooking.Application.Common;
using BarberBooking.Infrastructure.Email;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Emails;

/// <summary>
/// Runs the reminder scan every Email:ReminderScanMinutes (default 5): one scope per shop, because a scope
/// works in exactly one shop (tenant filters). Lives in Web because the outbox writer (templates) does.
/// Safe with two app instances: a reminder's key is unique, the loser of a race simply skips it.
/// </summary>
public sealed class ReminderService(
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    ILogger<ReminderService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.ReminderScanMinutes)));
        do
        {
            try
            {
                await ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Reminder scan failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    /// <summary>One scan over every shop that sends reminders. Also called by the tests.</summary>
    public static async Task<int> ScanAsync(IServiceScopeFactory scopes, CancellationToken cancellationToken)
    {
        List<int> shopIds;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            shopIds = await QueueRemindersHandler.ShopsWithRemindersAsync(db, cancellationToken);
        }

        var queued = 0;
        foreach (var shopId in shopIds)
        {
            await using var scope = scopes.CreateAsyncScope();
            queued += await scope.ServiceProvider.GetRequiredService<QueueRemindersHandler>().HandleAsync(shopId, cancellationToken);
        }
        return queued;
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        var queued = await ScanAsync(scopes, cancellationToken);
        if (queued > 0)
            logger.LogInformation("Queued {Count} appointment reminder(s)", queued);
    }
}
