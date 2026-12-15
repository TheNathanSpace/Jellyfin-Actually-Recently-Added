namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Services;

/// <summary>
/// Result of a reconcile or reset.
/// </summary>
public sealed class ReconcileReport
{
    /// <summary>
    /// Gets a value indicating whether the plugin is turned off.
    /// </summary>
    public bool Disabled { get; init; }

    /// <summary>
    /// Gets how many item dates were written back.
    /// </summary>
    public int Restored { get; init; }

    /// <summary>
    /// Gets a short message for the dashboard.
    /// </summary>
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Counts and recent activity copied off the worker thread.
/// </summary>
public sealed class LedgerSnapshot
{
    /// <summary>
    /// Gets an empty snapshot.
    /// </summary>
    public static LedgerSnapshot Empty { get; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether the first full pass has finished.
    /// </summary>
    public bool BaselineSeeded { get; init; }

    /// <summary>
    /// Gets or sets the tracked movie count.
    /// </summary>
    public int TrackedMovies { get; init; }

    /// <summary>
    /// Gets or sets the tracked episode count.
    /// </summary>
    public int TrackedEpisodes { get; init; }

    /// <summary>
    /// Gets or sets the number of dates written back.
    /// </summary>
    public long RestorationCount { get; init; }

    /// <summary>
    /// Gets or sets the last reconcile time.
    /// </summary>
    public DateTime? LastReconcileUtc { get; init; }

    /// <summary>
    /// Gets or sets recent activity, newest first.
    /// </summary>
    public IReadOnlyList<Core.ActivityEntry> RecentActivity { get; init; } = [];
}
