namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// What to do with a library item's added date.
/// </summary>
public enum DateAction
{
    /// <summary>
    /// The item has not been seen before. Record its current date.
    /// </summary>
    RecordNew,

    /// <summary>
    /// The item already has its recorded date.
    /// </summary>
    Keep,

    /// <summary>
    /// Write the recorded date back onto the item.
    /// </summary>
    Restore,

    /// <summary>
    /// Accept the item's current date as the new recorded date.
    /// </summary>
    AdoptNew,
}

/// <summary>
/// Decides whether a movie or episode keeps, restores, or replaces its recorded added date.
/// </summary>
public static class DatePolicy
{
    /// <summary>
    /// Chooses an action.
    /// </summary>
    /// <param name="itemId">Current Jellyfin item id.</param>
    /// <param name="itemDateUtc">Current Jellyfin added date.</param>
    /// <param name="match">Existing ledger entry, or <see langword="null"/>.</param>
    /// <param name="graceWindowDays">Re-add window. Zero preserves the original date forever.</param>
    /// <param name="manualEdit">The user edited this item's metadata.</param>
    /// <param name="utcNow">Current UTC time.</param>
    /// <returns>The date action to apply.</returns>
    public static DateAction Decide(
        Guid itemId,
        DateTime itemDateUtc,
        LedgerEntry? match,
        int graceWindowDays,
        bool manualEdit,
        DateTime utcNow)
    {
        if (match is null)
        {
            return DateAction.RecordNew;
        }

        if (manualEdit && match.LastKnownItemId == itemId)
        {
            return UtcTime.Same(itemDateUtc, match.OriginalDateCreatedUtc)
                ? DateAction.Keep
                : DateAction.AdoptNew;
        }

        var differentItem = match.LastKnownItemId is null || match.LastKnownItemId != itemId;
        if (match.LastRemovedUtc is DateTime removed && differentItem && graceWindowDays > 0)
        {
            if (utcNow - removed > TimeSpan.FromDays(graceWindowDays))
            {
                return DateAction.AdoptNew;
            }
        }

        if (UtcTime.Same(itemDateUtc, match.OriginalDateCreatedUtc))
        {
            return DateAction.Keep;
        }

        return DateAction.Restore;
    }
}
