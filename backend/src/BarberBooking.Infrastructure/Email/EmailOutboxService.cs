using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BarberBooking.Infrastructure.Email;

/// <summary>
/// The background sender: every few seconds, sends what is due (one scope and DbContext per round).
/// A single loop per app instance; several instances are safe because rows are claimed (see
/// <see cref="EmailOutboxProcessor"/>). Polling instead of a wake-up signal: a confirmation that arrives
/// ten seconds after booking is fine, and nothing can be missed.
/// </summary>
public sealed class EmailOutboxService(
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    ILogger<EmailOutboxService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds)));
        do
        {
            try
            {
                // A full batch means there may be more: go again at once.
                while (await ProcessBatchAsync(stoppingToken) >= options.Value.BatchSize) { }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                // E.g. the database is unreachable: log and try again next round; never stop the loop.
                logger.LogError(exception, "Email outbox round failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private async Task<int> ProcessBatchAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>().ProcessDueAsync(stoppingToken);
    }
}
