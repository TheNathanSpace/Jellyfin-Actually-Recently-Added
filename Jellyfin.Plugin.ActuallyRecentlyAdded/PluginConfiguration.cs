using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded;

/// <summary>
/// Dashboard settings for Actually Recently Added.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether automatic date restoration is on.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether movies are tracked.
    /// </summary>
    public bool TrackMovies { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether episodes are tracked.
    /// </summary>
    public bool TrackEpisodes { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether series "last episode added" dates are recalculated after a restore.
    /// </summary>
    public bool UpdateSeriesDates { get; set; } = true;

    /// <summary>
    /// Gets or sets how long a removed item can be gone and still keep its original date.
    /// Zero preserves the original date for any later re-add.
    /// </summary>
    public int ReAddGraceWindowDays { get; set; }

    /// <summary>
    /// Gets or sets library ids that the plugin ignores.
    /// </summary>
    public string[] ExcludedLibraryIds { get; set; } = [];
}
