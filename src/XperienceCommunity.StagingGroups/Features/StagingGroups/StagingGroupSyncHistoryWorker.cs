using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Site.XperienceCustomization.Features.StagingGroups;

internal sealed class StagingGroupSyncHistoryWorker(
    StagingGroupStatusWorker statusWorker, StagingGroupSyncHistory history,
    ILogger<StagingGroupSyncHistoryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await statusWorker.WaitForSchema(stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try { await history.Refresh(stoppingToken); }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Could not refresh synchronization history");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
