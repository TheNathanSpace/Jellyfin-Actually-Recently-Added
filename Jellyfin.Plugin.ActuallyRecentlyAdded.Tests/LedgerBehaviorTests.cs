using Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Tests;

public class LedgerBehaviorTests
{
    private static readonly Guid LibraryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly DateTime T0 = new(2021, 5, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime T1 = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Movie_upgrade_keeps_the_original_date()
    {
        var entries = new List<LedgerEntry>();
        var originalId = Guid.NewGuid();
        var context = new ApplyContext(T0, GraceWindowDays: 0, ManualEdit: false);
        LedgerEditor.Apply(entries, Movie(originalId, T0, "Inception (2010)", "Inception", 2010, "27205"), context);

        Assert.NotNull(LedgerEditor.MarkRemoved(entries, originalId, T1.AddMinutes(-1)));

        var replacementId = Guid.NewGuid();
        var result = LedgerEditor.Apply(
            entries,
            Movie(replacementId, T1, "Inception (2010)", "Inception", 2010, "27205"),
            new ApplyContext(T1, GraceWindowDays: 0, ManualEdit: false));

        Assert.Equal(DateAction.Restore, result.Action);
        Assert.True(result.ItemDateChanged);
        Assert.Equal(T0, result.Entry.OriginalDateCreatedUtc);
        Assert.Equal(replacementId, result.Entry.LastKnownItemId);
        Assert.Single(entries);
    }

    [Fact]
    public void New_episode_of_an_existing_show_is_recorded_as_new()
    {
        var entries = new List<LedgerEntry>();
        var context = new ApplyContext(T0, 0, false);
        LedgerEditor.Apply(entries, Episode(Guid.NewGuid(), T0, 1), context);
        var added = LedgerEditor.Apply(entries, Episode(Guid.NewGuid(), T1, 2), new ApplyContext(T1, 0, false));

        Assert.Equal(DateAction.RecordNew, added.Action);
        Assert.Equal(2, entries.Count);
        Assert.Equal(T1, added.Entry.OriginalDateCreatedUtc);
    }

    [Fact]
    public void Different_provider_id_does_not_match_a_shared_title()
    {
        var entries = new List<LedgerEntry>();
        LedgerEditor.Apply(
            entries,
            Movie(Guid.NewGuid(), T0, "The Thing (1982)", "The Thing", 1982, "1091"),
            new ApplyContext(T0, 0, false));

        var match = LedgerMatcher.Find(
            entries,
            Guid.NewGuid(),
            IdentityKeys.ForMovie(LibraryId, "The Thing (1982) Remaster", "The Thing", 1982, new Dictionary<string, string> { ["Tmdb"] = "999" }));

        Assert.Null(match);
    }

    [Fact]
    public void Folder_match_links_a_replacement_before_metadata_arrives()
    {
        var entries = new List<LedgerEntry>();
        var originalId = Guid.NewGuid();
        LedgerEditor.Apply(
            entries,
            Movie(originalId, T0, "Arrival (2016)", "Arrival", 2016, "329865"),
            new ApplyContext(T0, 0, false));
        LedgerEditor.MarkRemoved(entries, originalId, T1.AddMinutes(-2));

        var result = LedgerEditor.Apply(
            entries,
            Movie(Guid.NewGuid(), T1, "Arrival (2016)", "Arrival", 2016, providerId: null),
            new ApplyContext(T1, 0, false));

        Assert.Equal(DateAction.Restore, result.Action);
        Assert.Equal(T0, result.Entry.OriginalDateCreatedUtc);
    }

    [Fact]
    public void Late_provider_id_merges_into_the_older_entry()
    {
        var entries = new List<LedgerEntry>();
        var originalId = Guid.NewGuid();
        LedgerEditor.Apply(
            entries,
            Movie(originalId, T0, "Dune (2021)", "Dune", 2021, "438631"),
            new ApplyContext(T0, 0, false));
        LedgerEditor.MarkRemoved(entries, originalId, T1.AddMinutes(-3));

        var replacementId = Guid.NewGuid();
        LedgerEditor.Apply(
            entries,
            Movie(replacementId, T1, "Unmatched Folder", "Temp Name", 1999, providerId: null),
            new ApplyContext(T1, 0, false));
        Assert.Equal(2, entries.Count);

        var merged = LedgerEditor.Apply(
            entries,
            Movie(replacementId, T1, "Dune (2021)", "Dune", 2021, "438631"),
            new ApplyContext(T1, 0, false));

        Assert.Equal(DateAction.Restore, merged.Action);
        Assert.Equal(T0, merged.Entry.OriginalDateCreatedUtc);
        Assert.Equal(replacementId, merged.Entry.LastKnownItemId);
        Assert.Contains("movie:provider:tmdb:438631", merged.Entry.Keys);
        Assert.Single(entries);
    }

    [Fact]
    public void Ledger_roundtrip_preserves_entries()
    {
        var path = Path.Combine(Path.GetTempPath(), "ara-tests", Guid.NewGuid().ToString("N"), "ledger.json");
        var store = new LedgerStore(path);
        var document = new LedgerDocument
        {
            BaselineSeeded = true,
            RestorationCount = 4,
            Entries =
            [
                new LedgerEntry
                {
                    EntryId = Guid.NewGuid(),
                    Kind = MediaKind.Episode,
                    OriginalDateCreatedUtc = T0,
                    DisplayName = "Example Show S01E01",
                    Keys = ["episode:number:none:example show:s1:e1"],
                },
            ],
            RecentActivity =
            [
                new ActivityEntry
                {
                    Utc = T1,
                    Action = "Restored",
                    Name = "Example Show S01E01",
                    Detail = "Put the added date back.",
                },
            ],
        };

        store.Save(document);
        var loaded = store.Load();

        Assert.True(loaded.BaselineSeeded);
        Assert.Equal(4, loaded.RestorationCount);
        var entry = Assert.Single(loaded.Entries);
        Assert.Equal(MediaKind.Episode, entry.Kind);
        Assert.Equal(T0, entry.OriginalDateCreatedUtc);
        Assert.Equal("Restored", Assert.Single(loaded.RecentActivity).Action);
    }

    [Fact]
    public void Corrupt_ledger_is_not_replaced_by_an_empty_one()
    {
        var path = Path.Combine(Path.GetTempPath(), "ara-tests", Guid.NewGuid().ToString("N"), "ledger.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{not json");
        var store = new LedgerStore(path);

        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Equal("{not json", File.ReadAllText(path));
    }

    private static MediaSnapshot Movie(Guid id, DateTime added, string folder, string name, int year, string? providerId)
    {
        var providers = providerId is null
            ? null
            : new Dictionary<string, string> { ["Tmdb"] = providerId };
        return new MediaSnapshot(
            id,
            MediaKind.Movie,
            added,
            $"/media/movies/{folder}/{name}.mkv",
            name,
            null,
            IdentityKeys.ForMovie(LibraryId, folder, name, year, providers));
    }

    private static MediaSnapshot Episode(Guid id, DateTime added, int number)
    {
        return new MediaSnapshot(
            id,
            MediaKind.Episode,
            added,
            $"/media/shows/Example Show/Season 01/Example Show S01E{number:00}.mkv",
            $"Example Show S01E{number:00}",
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            IdentityKeys.ForEpisode(
                LibraryId,
                "Example Show",
                1,
                number,
                null,
                null,
                new Dictionary<string, string> { ["Tvdb"] = "555" }));
    }
}
