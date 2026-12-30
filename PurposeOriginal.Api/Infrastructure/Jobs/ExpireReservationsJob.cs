using PurposeOriginal.Api.Features.Ofe.Tickets;

namespace PurposeOriginal.Api.Infrastructure.Jobs;

/// <summary>Every minute: unpaid holds whose time is up become Expired and their places go back on sale.</summary>
public sealed class ExpireReservationsJob(IServiceScopeFactory scopes, ILogger<ExpireReservationsJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var expired = await scope.ServiceProvider.GetRequiredService<TicketOrderService>().ExpireHoldsAsync(stoppingToken);
                if (expired > 0) logger.LogInformation("Expired {Count} unpaid ticket holds.", expired);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Expiring ticket holds failed; will try again in a minute.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
