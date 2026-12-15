using Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Tests;

public class IdentityKeysTests
{
    private static readonly Guid LibraryId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    [Fact]
    public void Movie_keys_include_provider_folder_and_title()
    {
        var keys = IdentityKeys.ForMovie(
            LibraryId,
            "The Matrix (1999)",
            "The Matrix",
            1999,
            new Dictionary<string, string>
            {
                ["Tmdb"] = "603",
                ["TmdbCollection"] = "2344",
                ["Imdb"] = "tt0133093",
            });

        Assert.Contains("movie:provider:tmdb:603", keys);
        Assert.Contains("movie:provider:imdb:tt0133093", keys);
        Assert.DoesNotContain(keys, key => key.Contains("tmdbcollection", StringComparison.Ordinal));
        Assert.Contains($"movie:folder:{LibraryId:N}:the matrix (1999)", keys);
        Assert.Contains("movie:title:the matrix|1999", keys);
    }

    [Fact]
    public void Movie_title_year_can_come_from_the_folder_name()
    {
        var keys = IdentityKeys.ForMovie(LibraryId, "Arrival (2016)", name: null, year: null, providerIds: null);

        Assert.Contains("movie:title:arrival|2016", keys);
    }

    [Fact]
    public void Episode_keys_change_with_the_episode_number()
    {
        var seriesIds = new Dictionary<string, string> { ["Tvdb"] = "123" };
        var first = IdentityKeys.ForEpisode(LibraryId, "Example Show", 1, 1, null, null, seriesIds);
        var second = IdentityKeys.ForEpisode(LibraryId, "Example Show", 1, 2, null, null, seriesIds);

        Assert.Contains("episode:series-provider:tvdb:123:s1:e1", first);
        Assert.Contains($"episode:number:{LibraryId:N}:example show:s1:e1", first);
        Assert.DoesNotContain("episode:series-provider:tvdb:123:s1:e1", second);
        Assert.Contains("episode:series-provider:tvdb:123:s1:e2", second);
    }

    [Fact]
    public void Multi_episode_file_keeps_its_range_in_the_key()
    {
        var keys = IdentityKeys.ForEpisode(LibraryId, "Example Show", 1, 1, 2, null, null);

        Assert.Contains($"episode:number:{LibraryId:N}:example show:s1:e1-2", keys);
    }

    [Fact]
    public void Provider_keys_are_strong_and_folder_keys_are_not()
    {
        Assert.True(IdentityKeys.IsStrong("movie:provider:tmdb:603"));
        Assert.True(IdentityKeys.IsStrong("episode:series-provider:tvdb:1:s1:e1"));
        Assert.False(IdentityKeys.IsStrong("movie:folder:none:the matrix (1999)"));
        Assert.False(IdentityKeys.IsStrong("episode:number:none:example show:s1:e1"));
    }
}
