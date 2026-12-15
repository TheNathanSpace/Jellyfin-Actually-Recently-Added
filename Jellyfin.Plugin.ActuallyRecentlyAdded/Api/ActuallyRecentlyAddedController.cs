using Jellyfin.Plugin.ActuallyRecentlyAdded.Services;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Api;

/// <summary>
/// Admin API for status, reconcile, and reset.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("ActuallyRecentlyAdded")]
public sealed class ActuallyRecentlyAddedController : ControllerBase
{
    private readonly RestoreCoordinator _coordinator;
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<ActuallyRecentlyAddedController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActuallyRecentlyAddedController"/> class.
    /// </summary>
    /// <param name="coordinator">Restore coordinator.</param>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="logger">Logger.</param>
    public ActuallyRecentlyAddedController(
        RestoreCoordinator coordinator,
        ILibraryManager libraryManager,
        ILogger<ActuallyRecentlyAddedController> logger)
    {
        _coordinator = coordinator;
        _libraryManager = libraryManager;
        _logger = logger;
    }

    /// <summary>
    /// Gets plugin status, library ids, and recent activity.
    /// </summary>
    /// <returns>The current status.</returns>
    [HttpGet("Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<PluginStatusResponse> GetStatus()
    {
        return Ok(BuildStatus());
    }

    /// <summary>
    /// Reconciles the library and restores replaced-file dates.
    /// </summary>
    /// <returns>The status after reconcile.</returns>
    [HttpPost("Reconcile")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PluginStatusResponse>> Reconcile()
    {
        var report = await _coordinator.ReconcileAsync(progress: null, HttpContext.RequestAborted).ConfigureAwait(false);
        if (report.Disabled)
        {
            return Conflict(new { message = report.Message });
        }

        _logger.LogInformation("Dashboard reconcile: {Message}", report.Message);
        return Ok(BuildStatus());
    }

    /// <summary>
    /// Discards remembered dates and snapshots the dates currently stored in Jellyfin.
    /// </summary>
    /// <returns>The status after reset.</returns>
    [HttpPost("Reset")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PluginStatusResponse>> Reset()
    {
        var report = await _coordinator.ResetAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        if (report.Disabled)
        {
            return Conflict(new { message = report.Message });
        }

        _logger.LogInformation("Dashboard reset: {Message}", report.Message);
        return Ok(BuildStatus());
    }

    private PluginStatusResponse BuildStatus()
    {
        var configuration = Plugin.Instance?.Configuration;
        var snapshot = _coordinator.Snapshot;
        var libraries = new List<LibraryStatusRow>();
        try
        {
            foreach (var folder in _libraryManager.GetVirtualFolders())
            {
                libraries.Add(new LibraryStatusRow
                {
                    Id = folder.ItemId ?? string.Empty,
                    Name = folder.Name ?? string.Empty,
                    CollectionType = folder.CollectionType?.ToString(),
                });
            }
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Could not list libraries for the Actually Recently Added status page");
        }

        var activity = new List<ActivityStatusRow>(snapshot.RecentActivity.Count);
        foreach (var entry in snapshot.RecentActivity)
        {
            activity.Add(new ActivityStatusRow
            {
                Utc = entry.Utc,
                Action = entry.Action,
                Name = entry.Name,
                Detail = entry.Detail,
            });
        }

        return new PluginStatusResponse
        {
            IsEnabled = configuration?.IsEnabled ?? false,
            TrackMovies = configuration?.TrackMovies ?? true,
            TrackEpisodes = configuration?.TrackEpisodes ?? true,
            UpdateSeriesDates = configuration?.UpdateSeriesDates ?? true,
            ReAddGraceWindowDays = configuration is null ? 0 : Math.Max(0, configuration.ReAddGraceWindowDays),
            BaselineSeeded = snapshot.BaselineSeeded,
            TrackedMovies = snapshot.TrackedMovies,
            TrackedEpisodes = snapshot.TrackedEpisodes,
            RestorationCount = snapshot.RestorationCount,
            LastReconcileUtc = snapshot.LastReconcileUtc,
            ExcludedLibraryIds = configuration?.ExcludedLibraryIds ?? [],
            Libraries = libraries,
            RecentActivity = activity,
        };
    }
}
