namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// Finds the ledger entry that represents a library item.
/// </summary>
public static class LedgerMatcher
{
    /// <summary>
    /// Finds the entry for an item.
    /// Provider keys win. A provider id that does not match will not fall back onto a title or folder
    /// that already belongs to a different identified item.
    /// </summary>
    /// <param name="entries">Current ledger entries.</param>
    /// <param name="itemId">Jellyfin item id.</param>
    /// <param name="keys">Identity keys for the item.</param>
    /// <returns>The matching entry, or <see langword="null"/>.</returns>
    public static LedgerEntry? Find(IReadOnlyList<LedgerEntry> entries, Guid itemId, IReadOnlyList<string> keys)
    {
        var owners = new Dictionary<string, LedgerEntry?>(StringComparer.Ordinal);
        LedgerEntry? byItemId = null;
        foreach (var entry in entries)
        {
            if (entry.LastKnownItemId == itemId)
            {
                byItemId = entry;
            }

            foreach (var key in entry.Keys)
            {
                if (!owners.TryGetValue(key, out var existing))
                {
                    owners[key] = entry;
                }
                else if (existing is not null && !ReferenceEquals(existing, entry))
                {
                    owners[key] = null;
                }
            }
        }

        var strongHits = CountHits(owners, keys, strongOnly: true, snapshotHasStrongKeys: false);
        if (strongHits.Count > 0)
        {
            return Best(strongHits, itemId);
        }

        if (byItemId is not null)
        {
            return byItemId;
        }

        var snapshotHasStrongKeys = false;
        foreach (var key in keys)
        {
            if (IdentityKeys.IsStrong(key))
            {
                snapshotHasStrongKeys = true;
                break;
            }
        }

        var weakHits = CountHits(owners, keys, strongOnly: false, snapshotHasStrongKeys);
        if (weakHits.Count == 1)
        {
            foreach (var pair in weakHits)
            {
                return pair.Key;
            }
        }

        return null;
    }

    private static Dictionary<LedgerEntry, int> CountHits(
        Dictionary<string, LedgerEntry?> owners,
        IReadOnlyList<string> keys,
        bool strongOnly,
        bool snapshotHasStrongKeys)
    {
        var hits = new Dictionary<LedgerEntry, int>();
        foreach (var key in keys)
        {
            var strong = IdentityKeys.IsStrong(key);
            if (strongOnly != strong)
            {
                continue;
            }

            if (!owners.TryGetValue(key, out var owner) || owner is null)
            {
                continue;
            }

            if (!strong && snapshotHasStrongKeys && owner.Keys.Any(IdentityKeys.IsStrong))
            {
                continue;
            }

            hits.TryGetValue(owner, out var count);
            hits[owner] = count + 1;
        }

        return hits;
    }

    private static LedgerEntry Best(Dictionary<LedgerEntry, int> hits, Guid itemId)
    {
        LedgerEntry? best = null;
        var bestCount = -1;
        foreach (var pair in hits)
        {
            if (best is null || pair.Value > bestCount)
            {
                best = pair.Key;
                bestCount = pair.Value;
                continue;
            }

            if (pair.Value != bestCount)
            {
                continue;
            }

            var candidateIsItem = pair.Key.LastKnownItemId == itemId;
            var bestIsItem = best.LastKnownItemId == itemId;
            if (candidateIsItem && !bestIsItem)
            {
                best = pair.Key;
                continue;
            }

            if (candidateIsItem == bestIsItem && pair.Key.OriginalDateCreatedUtc < best.OriginalDateCreatedUtc)
            {
                best = pair.Key;
            }
        }

        return best!;
    }
}
