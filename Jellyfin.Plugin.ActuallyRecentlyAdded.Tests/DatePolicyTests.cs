using Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Tests;

public class DatePolicyTests
{
    private static readonly DateTime Original = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Missing_entry_is_recorded()
    {
        var action = DatePolicy.Decide(Guid.NewGuid(), Now, match: null, graceWindowDays: 0, manualEdit: false, Now);

        Assert.Equal(DateAction.RecordNew, action);
    }

    [Fact]
    public void Same_date_is_kept()
    {
        var itemId = Guid.NewGuid();
        var action = DatePolicy.Decide(itemId, Original.AddSeconds(1), Entry(itemId, removed: null), graceWindowDays: 0, manualEdit: false, Now);

        Assert.Equal(DateAction.Keep, action);
    }

    [Fact]
    public void Replaced_file_is_restored_when_grace_is_forever()
    {
        var entry = Entry(itemId: null, removed: Now.AddMinutes(-5));
        var action = DatePolicy.Decide(Guid.NewGuid(), Now, entry, graceWindowDays: 0, manualEdit: false, Now);

        Assert.Equal(DateAction.Restore, action);
    }

    [Fact]
    public void Readd_inside_the_grace_window_is_restored()
    {
        var entry = Entry(itemId: null, removed: Now.AddDays(-2));
        var action = DatePolicy.Decide(Guid.NewGuid(), Now, entry, graceWindowDays: 7, manualEdit: false, Now);

        Assert.Equal(DateAction.Restore, action);
    }

    [Fact]
    public void Readd_outside_the_grace_window_is_adopted()
    {
        var entry = Entry(itemId: null, removed: Now.AddDays(-10));
        var action = DatePolicy.Decide(Guid.NewGuid(), Now, entry, graceWindowDays: 7, manualEdit: false, Now);

        Assert.Equal(DateAction.AdoptNew, action);
    }

    [Fact]
    public void Manual_date_change_is_adopted()
    {
        var itemId = Guid.NewGuid();
        var action = DatePolicy.Decide(itemId, Now, Entry(itemId, removed: null), graceWindowDays: 0, manualEdit: true, Now);

        Assert.Equal(DateAction.AdoptNew, action);
    }

    [Fact]
    public void Manual_save_with_the_same_date_is_kept()
    {
        var itemId = Guid.NewGuid();
        var action = DatePolicy.Decide(itemId, Original, Entry(itemId, removed: null), graceWindowDays: 0, manualEdit: true, Now);

        Assert.Equal(DateAction.Keep, action);
    }

    private static LedgerEntry Entry(Guid? itemId, DateTime? removed)
    {
        return new LedgerEntry
        {
            EntryId = Guid.NewGuid(),
            Kind = MediaKind.Movie,
            OriginalDateCreatedUtc = Original,
            LastKnownItemId = itemId,
            LastRemovedUtc = removed,
        };
    }
}
