using System.Globalization;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.ActuallyRecentlyAdded.Core;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Services;

/// <summary>
/// Maps a Jellyfin item to a <see cref="MediaSnapshot"/>.
/// </summary>
public static class MediaSnapshotFactory
{
    /// <summary>
    /// Creates a snapshot for a movie or episode the plugin should track.
    /// </summary>
    /// <param name="item">Library item.</param>
    /// <param name="parent">Parent supplied by the library event, when Jellyfin has one.</param>
    /// <param name="configuration">Current plugin configuration.</param>
    /// <param name="excludedLibraryIds">Libraries the plugin ignores.</param>
    /// <returns>A snapshot, or <see langword="null"/> when the item is out of scope.</returns>
    public static MediaSnapshot? TryCreate(
        BaseItem item,
        BaseItem? parent,
        PluginConfiguration configuration,
        HashSet<Guid> excludedLibraryIds)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(excludedLibraryIds);

        if (item.IsVirtualItem || string.IsNullOrWhiteSpace(item.Path) || item.SourceType != SourceType.Library)
        {
            return null;
        }

        var libraryId = FindLibraryId(item, parent);
        if (libraryId != Guid.Empty && excludedLibraryIds.Contains(libraryId))
        {
            return null;
        }

        if (item is Movie movie)
        {
            if (!configuration.TrackMovies)
            {
                return null;
            }

            var folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(movie.Path));
            var keys = IdentityKeys.ForMovie(libraryId, folder, movie.Name, movie.ProductionYear, movie.ProviderIds);
            return new MediaSnapshot(
                movie.Id,
                MediaKind.Movie,
                UtcTime.Normalize(movie.DateCreated),
                movie.Path,
                string.IsNullOrWhiteSpace(movie.Name) ? folder ?? movie.Path : movie.Name,
                null,
                keys);
        }

        if (item is Episode episode)
        {
            if (!configuration.TrackEpisodes)
            {
                return null;
            }

            var series = SafeSeries(episode);
            var keys = IdentityKeys.ForEpisode(
                libraryId,
                SeriesFolderName(episode, series),
                episode.ParentIndexNumber,
                episode.IndexNumber,
                episode.IndexNumberEnd,
                episode.ProviderIds,
                series?.ProviderIds);
            return new MediaSnapshot(
                episode.Id,
                MediaKind.Episode,
                UtcTime.Normalize(episode.DateCreated),
                episode.Path,
                EpisodeDisplayName(episode, series),
                SeriesId(episode, series),
                keys);
        }

        return null;
    }

    private static Guid FindLibraryId(BaseItem item, BaseItem? parent)
    {
        var fromItem = WalkLibraryId(item);
        if (fromItem != Guid.Empty)
        {
            return fromItem;
        }

        return parent is null || ReferenceEquals(parent, item) ? Guid.Empty : WalkLibraryId(parent);
    }

    private static Guid WalkLibraryId(BaseItem start)
    {
        var current = start;
        Guid found = Guid.Empty;
        for (var guard = 0; current is not null && guard < 30; guard++)
        {
            if (current is CollectionFolder folder && folder.Id != Guid.Empty)
            {
                found = folder.Id;
            }

            try
            {
                current = current.GetParent();
            }
            catch (Exception)
            {
                break;
            }
        }

        return found;
    }

    private static Series? SafeSeries(Episode episode)
    {
        try
        {
            return episode.Series;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Guid? SeriesId(Episode episode, Series? series)
    {
        if (episode.SeriesId != Guid.Empty)
        {
            return episode.SeriesId;
        }

        return series is null || series.Id == Guid.Empty ? null : series.Id;
    }

    private static string SeriesFolderName(Episode episode, Series? series)
    {
        var seriesPath = series?.Path;
        if (!string.IsNullOrWhiteSpace(seriesPath))
        {
            return System.IO.Path.GetFileName(seriesPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
        }

        Season? season = null;
        try
        {
            season = episode.Season;
        }
        catch (Exception)
        {
            season = null;
        }

        if (!string.IsNullOrWhiteSpace(season?.Path))
        {
            var parent = System.IO.Path.GetDirectoryName(season.Path);
            if (!string.IsNullOrWhiteSpace(parent))
            {
                return System.IO.Path.GetFileName(parent);
            }
        }

        var directory = System.IO.Path.GetDirectoryName(episode.Path);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return string.Empty;
        }

        var folder = System.IO.Path.GetFileName(directory);
        if (IsSeasonFolder(folder))
        {
            var seriesDirectory = System.IO.Path.GetDirectoryName(directory);
            if (!string.IsNullOrWhiteSpace(seriesDirectory))
            {
                return System.IO.Path.GetFileName(seriesDirectory);
            }
        }

        return folder;
    }

    private static bool IsSeasonFolder(string folder)
    {
        return folder.StartsWith("season", StringComparison.OrdinalIgnoreCase)
            || folder.Equals("specials", StringComparison.OrdinalIgnoreCase);
    }

    private static string EpisodeDisplayName(Episode episode, Series? series)
    {
        var seriesName = episode.SeriesName;
        if (string.IsNullOrWhiteSpace(seriesName))
        {
            seriesName = series?.Name ?? episode.Name ?? "Episode";
        }

        if (episode.ParentIndexNumber is int season && episode.IndexNumber is int number)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{seriesName} S{season:00}E{number:00}");
        }

        return string.IsNullOrWhiteSpace(episode.Name) ? seriesName : episode.Name;
    }
}
