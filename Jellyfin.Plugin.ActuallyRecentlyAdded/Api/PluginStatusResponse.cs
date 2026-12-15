namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Api;

/// <summary>
/// One library shown on the plugin page.
/// </summary>
public sealed class LibraryStatusRow
{
    /// <summary>
    /// Gets or sets the library id.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the library name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the collection type.
    /// </summary>
    public string? CollectionType { get; set; }
}

/// <summary>
/// One activity row for the plugin page.
/// </summary>
public sealed class ActivityStatusRow
{
    /// <summary>
    /// Gets or sets when the activity happened.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets the action name.
    /// </summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the item name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets extra detail.
    /// </summary>
    public string Detail { get; set; } = string.Empty;
}

/// <summary>
/// Status payload for the dashboard page and admin API.
/// </summary>
public sealed class PluginStatusResponse
{
    /// <summary>
    /// Gets or sets a value indicating whether the plugin is enabled.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether movies are tracked.
    /// </summary>
    public bool TrackMovies { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether episodes are tracked.
    /// </summary>
    public bool TrackEpisodes { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether series dates are updated.
    /// </summary>
    public bool UpdateSeriesDates { get; set; }

    /// <summary>
    /// Gets or sets the re-add grace window in days. Zero preserves the original date forever.
    /// </summary>
    public int ReAddGraceWindowDays { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the first snapshot has finished.
    /// </summary>
    public bool BaselineSeeded { get; set; }

    /// <summary>
    /// Gets or sets the tracked movie count.
    /// </summary>
    public int TrackedMovies { get; set; }

    /// <summary>
    /// Gets or sets the tracked episode count.
    /// </summary>
    public int TrackedEpisodes { get; set; }

    /// <summary>
    /// Gets or sets how many dates have been written back.
    /// </summary>
    public long RestorationCount { get; set; }

    /// <summary>
    /// Gets or sets the last reconcile time.
    /// </summary>
    public DateTime? LastReconcileUtc { get; set; }

    /// <summary>
    /// Gets or sets excluded library ids.
    /// </summary>
    public IReadOnlyList<string> ExcludedLibraryIds { get; set; } = [];

    /// <summary>
    /// Gets or sets known libraries.
    /// </summary>
    public IReadOnlyList<LibraryStatusRow> Libraries { get; set; } = [];

    /// <summary>
    /// Gets or sets recent activity, newest first.
    /// </summary>
    public IReadOnlyList<ActivityStatusRow> RecentActivity { get; set; } = [];
}
