using PurposeOriginal.Api.Infrastructure.Email;

namespace PurposeOriginal.Api.Infrastructure.Jobs;

/// <summary>
/// Every minute: sends due emails. Only registered when an email sender exists and Jobs:Enabled is true;
/// without a provider, emails simply stay Pending until one is connected.
/// </summary>
public sealed class SendOutboundEmailsJob(IServiceScopeFactory scopes, ILogger<SendOutboundEmailsJob> logger) : BackgroundService
{
    private const int BatchSize = 20;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                int processed;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    processed = await scope.ServiceProvider.GetRequiredService<OutboundEmailProcessor>().SendDueAsync(BatchSize, stoppingToken);
                } while (processed == BatchSize && !stoppingToken.IsCancellationRequested);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Sending queued emails failed; will try again next minute.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>Daily: deletes Sent emails older than 30 days.</summary>
public sealed class DeleteOldSentEmailsJob(IServiceScopeFactory scopes, ILogger<DeleteOldSentEmailsJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var deleted = await scope.ServiceProvider.GetRequiredService<OutboundEmailProcessor>().DeleteOldSentAsync(stoppingToken);
                if (deleted > 0) logger.LogInformation("Deleted {Count} sent emails older than 30 days.", deleted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Deleting old sent emails failed; will try again tomorrow.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
