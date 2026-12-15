namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// One logical movie or episode and the added date it should keep.
/// </summary>
public sealed class LedgerEntry
{
    /// <summary>
    /// Gets or sets the ledger id.
    /// </summary>
    public Guid EntryId { get; set; }

    /// <summary>
    /// Gets or sets the media kind.
    /// </summary>
    public MediaKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the added date that Recently Added should use.
    /// </summary>
    public DateTime OriginalDateCreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin item id last seen for this logical item.
    /// Cleared when the item is removed.
    /// </summary>
    public Guid? LastKnownItemId { get; set; }

    /// <summary>
    /// Gets or sets the last file path seen for this logical item.
    /// </summary>
    public string? LastKnownPath { get; set; }

    /// <summary>
    /// Gets or sets the display name.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets when the item was removed from the library.
    /// </summary>
    public DateTime? LastRemovedUtc { get; set; }

    /// <summary>
    /// Gets or sets when this logical item was first recorded.
    /// </summary>
    public DateTime FirstSeenUtc { get; set; }

    /// <summary>
    /// Gets or sets when this logical item was last seen.
    /// </summary>
    public DateTime LastSeenUtc { get; set; }

    /// <summary>
    /// Gets or sets identity keys that point at this entry.
    /// </summary>
    public List<string> Keys { get; set; } = [];
}

/// <summary>
/// A short status-page record of a restore, adoption, or reset.
/// </summary>
public sealed class ActivityEntry
{
    /// <summary>
    /// Gets or sets when the activity happened.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets the action name.
    /// </summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the item name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets extra detail.
    /// </summary>
    public string Detail { get; set; } = string.Empty;
}

/// <summary>
/// Persisted plugin ledger.
/// </summary>
public sealed class LedgerDocument
{
    /// <summary>
    /// Gets or sets the file schema version.
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// Gets or sets a value indicating whether a full library snapshot has completed.
    /// </summary>
    public bool BaselineSeeded { get; set; }

    /// <summary>
    /// Gets or sets the last reconcile time.
    /// </summary>
    public DateTime? LastReconcileUtc { get; set; }

    /// <summary>
    /// Gets or sets how many added dates have been written back.
    /// </summary>
    public long RestorationCount { get; set; }

    /// <summary>
    /// Gets or sets tracked movies and episodes.
    /// </summary>
    public List<LedgerEntry> Entries { get; set; } = [];

    /// <summary>
    /// Gets or sets recent activity, newest first.
    /// </summary>
    public List<ActivityEntry> RecentActivity { get; set; } = [];
}
