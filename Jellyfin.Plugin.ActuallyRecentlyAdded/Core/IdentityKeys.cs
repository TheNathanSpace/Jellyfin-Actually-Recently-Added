using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// Builds stable identity keys for movies and episodes.
/// Provider keys survive a folder rename. Folder and episode-number keys match a replacement before metadata arrives.
/// </summary>
public static partial class IdentityKeys
{
    private static readonly HashSet<string> MovieProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "imdb",
        "tmdb",
        "tvdb",
        "wikidata",
    };

    private static readonly HashSet<string> EpisodeProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "imdb",
        "tmdb",
        "tvdb",
        "tvmaze",
        "wikidata",
    };

    private static readonly HashSet<string> SeriesProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "imdb",
        "tmdb",
        "tvdb",
        "tvmaze",
        "wikidata",
    };

    /// <summary>
    /// Returns <see langword="true"/> when a key is a provider id rather than a path or title fallback.
    /// </summary>
    /// <param name="key">Ledger key.</param>
    /// <returns><see langword="true"/> for provider keys.</returns>
    public static bool IsStrong(string key)
    {
        return key.StartsWith("movie:provider:", StringComparison.Ordinal)
            || key.StartsWith("episode:provider:", StringComparison.Ordinal)
            || key.StartsWith("episode:series-provider:", StringComparison.Ordinal);
    }

    /// <summary>
    /// Builds movie keys.
    /// </summary>
    /// <param name="libraryId">Library id. <see cref="Guid.Empty"/> when the library is unknown.</param>
    /// <param name="folderName">Movie folder name.</param>
    /// <param name="name">Movie title from Jellyfin.</param>
    /// <param name="year">Release year.</param>
    /// <param name="providerIds">Provider ids on the movie.</param>
    /// <returns>Keys, strongest first.</returns>
    public static IReadOnlyList<string> ForMovie(
        Guid libraryId,
        string? folderName,
        string? name,
        int? year,
        IReadOnlyDictionary<string, string>? providerIds)
    {
        var keys = new List<string>();
        AddProviderKeys(keys, "movie:provider:", providerIds, MovieProviders, span: null);

        var folder = Normalize(folderName);
        if (folder.Length > 0)
        {
            keys.Add(string.Create(CultureInfo.InvariantCulture, $"movie:folder:{LibraryToken(libraryId)}:{folder}"));
        }

        var (parsedTitle, parsedYear) = ParseTitleYear(folderName);
        var title = Normalize(name);
        if (title.Length == 0)
        {
            title = parsedTitle;
        }

        var resolvedYear = year ?? parsedYear;
        if (title.Length > 0 && resolvedYear is int releaseYear)
        {
            keys.Add(string.Create(CultureInfo.InvariantCulture, $"movie:title:{title}|{releaseYear}"));
        }

        return keys;
    }

    /// <summary>
    /// Builds episode keys. A different season or episode number produces a different key, so a new episode stays new.
    /// </summary>
    /// <param name="libraryId">Library id. <see cref="Guid.Empty"/> when the library is unknown.</param>
    /// <param name="seriesFolderName">Series folder name.</param>
    /// <param name="seasonNumber">Season number. Zero is a valid specials season.</param>
    /// <param name="episodeNumber">Episode number.</param>
    /// <param name="episodeNumberEnd">Last episode number for a multi-episode file.</param>
    /// <param name="episodeProviderIds">Provider ids on the episode.</param>
    /// <param name="seriesProviderIds">Provider ids on the series.</param>
    /// <returns>Keys, strongest first.</returns>
    public static IReadOnlyList<string> ForEpisode(
        Guid libraryId,
        string? seriesFolderName,
        int? seasonNumber,
        int? episodeNumber,
        int? episodeNumberEnd,
        IReadOnlyDictionary<string, string>? episodeProviderIds,
        IReadOnlyDictionary<string, string>? seriesProviderIds)
    {
        var keys = new List<string>();
        AddProviderKeys(keys, "episode:provider:", episodeProviderIds, EpisodeProviders, span: null);

        string? span = null;
        if (seasonNumber is int season && episodeNumber is int episode)
        {
            span = EpisodeSpan(season, episode, episodeNumberEnd);
            AddProviderKeys(keys, "episode:series-provider:", seriesProviderIds, SeriesProviders, span);
        }

        var folder = Normalize(seriesFolderName);
        if (span is not null && folder.Length > 0)
        {
            keys.Add(string.Create(CultureInfo.InvariantCulture, $"episode:number:{LibraryToken(libraryId)}:{folder}:{span}"));
        }

        return keys;
    }

    /// <summary>
    /// Normalizes a folder or title for comparison.
    /// </summary>
    /// <param name="value">Raw text.</param>
    /// <returns>Trimmed lowercase text with collapsed whitespace.</returns>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var text = value.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                if (builder.Length > 0)
                {
                    pendingSpace = true;
                }

                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        while (builder.Length > 0 && builder[^1] == '.')
        {
            builder.Length--;
        }

        return builder.ToString();
    }

    private static void AddProviderKeys(
        List<string> keys,
        string prefix,
        IReadOnlyDictionary<string, string>? providerIds,
        HashSet<string> allow,
        string? span)
    {
        if (providerIds is null)
        {
            return;
        }

        foreach (var pair in providerIds.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value) || !allow.Contains(pair.Key))
            {
                continue;
            }

            var id = pair.Value.Trim().ToLowerInvariant();
            if (id.Length == 0)
            {
                continue;
            }

            var provider = pair.Key.Trim().ToLowerInvariant();
            var key = span is null
                ? string.Create(CultureInfo.InvariantCulture, $"{prefix}{provider}:{id}")
                : string.Create(CultureInfo.InvariantCulture, $"{prefix}{provider}:{id}:{span}");
            keys.Add(key);
        }
    }

    private static string EpisodeSpan(int season, int episode, int? episodeNumberEnd)
    {
        if (episodeNumberEnd is int end && end > episode)
        {
            return string.Create(CultureInfo.InvariantCulture, $"s{season}:e{episode}-{end}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"s{season}:e{episode}");
    }

    private static string LibraryToken(Guid libraryId)
    {
        return libraryId == Guid.Empty ? "none" : libraryId.ToString("N");
    }

    private static (string Title, int? Year) ParseTitleYear(string? folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
        {
            return (string.Empty, null);
        }

        var match = TitleYearPattern().Match(folderName.Trim());
        if (!match.Success)
        {
            return (Normalize(folderName), null);
        }

        var year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
        return (Normalize(match.Groups["title"].Value), year);
    }

    [GeneratedRegex(@"^(?<title>.+?)\s*\((?<year>\d{4})\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex TitleYearPattern();
}
