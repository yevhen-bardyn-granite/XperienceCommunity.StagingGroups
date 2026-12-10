using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Site.XperienceCustomization.Features.StagingGroups;

public sealed class StagingGroupStatusWorker(IServiceScopeFactory scopes, ILogger<StagingGroupStatusWorker> logger) : BackgroundService
{
    private readonly SemaphoreSlim refreshRequested = new(0, 1);
    private readonly TaskCompletionSource schemaReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal void MarkSchemaReady() => schemaReady.TrySetResult();

    internal Task WaitForSchema(CancellationToken cancellationToken) => schemaReady.Task.WaitAsync(cancellationToken);

    internal void RequestRefresh()
    {
        lock (refreshRequested)
        {
            if (refreshRequested.CurrentCount == 0) refreshRequested.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await WaitForSchema(stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IStagingGroupStatusService>().RefreshAll(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not refresh staging-group statuses");
            }
            try { await refreshRequested.WaitAsync(TimeSpan.FromSeconds(30), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
