using Jellyfin.Plugin.ActuallyRecentlyAdded.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Tasks;

/// <summary>
/// Restores dates after Jellyfin finishes a library scan.
/// </summary>
public sealed class ReconcilePostScanTask : ILibraryPostScanTask
{
    private readonly RestoreCoordinator _coordinator;
    private readonly ILogger<ReconcilePostScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReconcilePostScanTask"/> class.
    /// </summary>
    /// <param name="coordinator">Restore coordinator.</param>
    /// <param name="logger">Logger.</param>
    public ReconcilePostScanTask(RestoreCoordinator coordinator, ILogger<ReconcilePostScanTask> logger)
    {
        _coordinator = coordinator;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var report = await _coordinator.ReconcileAsync(progress, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Post-scan reconcile: {Message}", report.Message);
    }
}

/// <summary>
/// Scheduled safety net for date restoration.
/// </summary>
public sealed class ReconcileScheduledTask : IScheduledTask
{
    private readonly RestoreCoordinator _coordinator;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReconcileScheduledTask"/> class.
    /// </summary>
    /// <param name="coordinator">Restore coordinator.</param>
    public ReconcileScheduledTask(RestoreCoordinator coordinator)
    {
        _coordinator = coordinator;
    }

    /// <inheritdoc />
    public string Name => "Sync Actually Recently Added";

    /// <inheritdoc />
    public string Key => "ActuallyRecentlyAddedSync";

    /// <inheritdoc />
    public string Description => "Restores the original added date on movies and episodes whose files were replaced.";

    /// <inheritdoc />
    public string Category => "Library";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        await _coordinator.ReconcileAsync(progress, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.IntervalTrigger,
            IntervalTicks = TimeSpan.FromHours(12).Ticks,
        };
    }
}
