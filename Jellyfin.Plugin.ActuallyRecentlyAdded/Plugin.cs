using System.Globalization;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded;

/// <summary>
/// Jellyfin plugin entry point.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Plugin id. Also stored as the assembly <see cref="System.Runtime.InteropServices.GuidAttribute"/>.
    /// </summary>
    public static readonly Guid PluginId = Guid.Parse("9bbc9250-ab57-40fd-96ba-a71991403bc0");

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Server application paths.</param>
    /// <param name="xmlSerializer">XML serializer used for plugin configuration.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        if (Id == Guid.Empty)
        {
            SetId(PluginId);
        }
    }

    /// <summary>
    /// Gets the loaded plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Actually Recently Added";

    /// <inheritdoc />
    public override string Description =>
        "Keeps Recently Added limited to movies and episodes that are actually new. Replaced files keep the date they were first added.";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "ActuallyRecentlyAdded",
            DisplayName = Name,
            EmbeddedResourcePath = "Jellyfin.Plugin.ActuallyRecentlyAdded.Configuration.configPage.html",
        };
    }

    /// <summary>
    /// Parses excluded library ids from configuration, skipping blank or invalid values.
    /// </summary>
    /// <returns>Library ids the plugin ignores.</returns>
    public HashSet<Guid> GetExcludedLibraryIds()
    {
        var ids = new HashSet<Guid>();
        foreach (var value in Configuration.ExcludedLibraryIds ?? [])
        {
            if (Guid.TryParse(value, out var id) && id != Guid.Empty)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    /// Returns the configured re-add window, treating negative numbers as zero.
    /// </summary>
    /// <returns>Grace window in days.</returns>
    public int GetGraceWindowDays()
    {
        return Math.Max(0, Configuration.ReAddGraceWindowDays);
    }

    /// <summary>
    /// Formats a UTC timestamp for logs and the status page.
    /// </summary>
    /// <param name="value">UTC timestamp.</param>
    /// <returns>A culture-invariant timestamp.</returns>
    public static string FormatUtc(DateTime value)
    {
        return Core.UtcTime.Normalize(value).ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
