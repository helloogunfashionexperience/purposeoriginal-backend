using PurposeOriginal.Api.Features.Ofe.Models;

namespace PurposeOriginal.Api.Infrastructure.Jobs;

/// <summary>Hourly: deletes uploads that never became part of an application within 24 hours.</summary>
public sealed class CleanupPendingFilesJob(IServiceScopeFactory scopes, ILogger<CleanupPendingFilesJob> logger) : BackgroundService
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
                var deleted = await scope.ServiceProvider.GetRequiredService<FileUploadService>().DeleteStalePendingAsync(stoppingToken);
                if (deleted > 0) logger.LogInformation("Deleted {Count} unused uploads older than 24 hours.", deleted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Cleaning up unused uploads failed; will try again next hour.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
