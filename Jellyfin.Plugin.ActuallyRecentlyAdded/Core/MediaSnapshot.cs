namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// Library item reduced to the fields the ledger needs.
/// </summary>
/// <param name="ItemId">Jellyfin item id. This changes when the file path changes.</param>
/// <param name="Kind">Movie or episode.</param>
/// <param name="DateCreatedUtc">Current Jellyfin added date.</param>
/// <param name="Path">Current file path.</param>
/// <param name="DisplayName">Name used in logs and the status page.</param>
/// <param name="SeriesId">Series id for an episode. Empty for movies.</param>
/// <param name="Keys">Identity keys, strongest first.</param>
public sealed record MediaSnapshot(
    Guid ItemId,
    MediaKind Kind,
    DateTime DateCreatedUtc,
    string? Path,
    string DisplayName,
    Guid? SeriesId,
    IReadOnlyList<string> Keys);
