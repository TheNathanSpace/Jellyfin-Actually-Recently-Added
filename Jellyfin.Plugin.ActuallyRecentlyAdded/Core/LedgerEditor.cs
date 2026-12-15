namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// Inputs for applying a snapshot to the ledger.
/// </summary>
/// <param name="UtcNow">Current UTC time.</param>
/// <param name="GraceWindowDays">Re-add window. Zero preserves the original date forever.</param>
/// <param name="ManualEdit">The user edited this item's metadata.</param>
public readonly record struct ApplyContext(DateTime UtcNow, int GraceWindowDays, bool ManualEdit);

/// <summary>
/// Result of applying one item to the ledger.
/// </summary>
/// <param name="Action">Action taken.</param>
/// <param name="Entry">Ledger entry after the change.</param>
/// <param name="ItemDateChanged"><see langword="true"/> when Jellyfin's added date should be overwritten.</param>
public readonly record struct ApplyResult(DateAction Action, LedgerEntry Entry, bool ItemDateChanged);

/// <summary>
/// Mutates the in-memory ledger for one item or removal.
/// </summary>
public static class LedgerEditor
{
    /// <summary>
    /// Records, keeps, restores, or adopts a snapshot.
    /// </summary>
    /// <param name="entries">Ledger entries. The list may gain or lose an entry.</param>
    /// <param name="snapshot">Item snapshot.</param>
    /// <param name="context">Clock, grace window, and manual-edit flag.</param>
    /// <returns>The action and the entry that now represents the item.</returns>
    public static ApplyResult Apply(List<LedgerEntry> entries, MediaSnapshot snapshot, ApplyContext context)
    {
        var match = LedgerMatcher.Find(entries, snapshot.ItemId, snapshot.Keys);
        var action = DatePolicy.Decide(
            snapshot.ItemId,
            snapshot.DateCreatedUtc,
            match,
            Math.Max(0, context.GraceWindowDays),
            context.ManualEdit,
            context.UtcNow);

        if (action == DateAction.RecordNew || match is null)
        {
            var created = new LedgerEntry
            {
                EntryId = Guid.NewGuid(),
                Kind = snapshot.Kind,
                OriginalDateCreatedUtc = UtcTime.Normalize(snapshot.DateCreatedUtc),
                FirstSeenUtc = context.UtcNow,
            };
            Bind(entries, created, snapshot, context.UtcNow);
            entries.Add(created);
            DetachStale(entries, created, snapshot.ItemId);
            return new ApplyResult(DateAction.RecordNew, created, false);
        }

        if (action == DateAction.AdoptNew)
        {
            match.OriginalDateCreatedUtc = UtcTime.Normalize(snapshot.DateCreatedUtc);
        }

        Bind(entries, match, snapshot, context.UtcNow);
        match.LastRemovedUtc = null;
        DetachStale(entries, match, snapshot.ItemId);

        var dateChanged = action == DateAction.Restore
            && !UtcTime.Same(snapshot.DateCreatedUtc, match.OriginalDateCreatedUtc);
        return new ApplyResult(action, match, dateChanged);
    }

    /// <summary>
    /// Marks the entry for a removed Jellyfin item. Keys stay so a replacement file can match.
    /// </summary>
    /// <param name="entries">Ledger entries.</param>
    /// <param name="itemId">Removed Jellyfin item id.</param>
    /// <param name="utcNow">Current UTC time.</param>
    /// <returns>The entry that was marked, or <see langword="null"/> when the item was not tracked.</returns>
    public static LedgerEntry? MarkRemoved(List<LedgerEntry> entries, Guid itemId, DateTime utcNow)
    {
        LedgerEntry? match = null;
        foreach (var entry in entries)
        {
            if (entry.LastKnownItemId == itemId)
            {
                match = entry;
                break;
            }
        }

        if (match is null)
        {
            return null;
        }

        match.LastRemovedUtc = utcNow;
        match.LastKnownItemId = null;
        match.LastSeenUtc = utcNow;
        return match;
    }

    private static void Bind(List<LedgerEntry> entries, LedgerEntry target, MediaSnapshot snapshot, DateTime utcNow)
    {
        target.Kind = snapshot.Kind;
        target.LastKnownItemId = snapshot.ItemId;
        target.LastKnownPath = snapshot.Path;
        target.DisplayName = string.IsNullOrWhiteSpace(snapshot.DisplayName) ? target.DisplayName : snapshot.DisplayName;
        target.LastSeenUtc = utcNow;

        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (ReferenceEquals(entry, target))
            {
                continue;
            }

            foreach (var key in entry.Keys)
            {
                taken.Add(key);
            }
        }

        foreach (var key in snapshot.Keys)
        {
            if (taken.Contains(key) || target.Keys.Contains(key, StringComparer.Ordinal))
            {
                continue;
            }

            target.Keys.Add(key);
        }
    }

    private static void DetachStale(List<LedgerEntry> entries, LedgerEntry canonical, Guid itemId)
    {
        for (var index = entries.Count - 1; index >= 0; index--)
        {
            var entry = entries[index];
            if (ReferenceEquals(entry, canonical) || entry.LastKnownItemId != itemId)
            {
                continue;
            }

            entry.LastKnownItemId = null;
            var identified = false;
            foreach (var key in entry.Keys)
            {
                if (IdentityKeys.IsStrong(key))
                {
                    identified = true;
                    break;
                }
            }

            if (!identified)
            {
                entries.RemoveAt(index);
            }
        }
    }
}
