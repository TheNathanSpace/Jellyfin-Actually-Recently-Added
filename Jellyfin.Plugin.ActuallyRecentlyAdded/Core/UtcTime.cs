namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// UTC helpers. Jellyfin sometimes stores UTC values with <see cref="DateTimeKind.Unspecified"/>.
/// </summary>
public static class UtcTime
{
    /// <summary>
    /// Timestamps within this many seconds are the same added date.
    /// </summary>
    public const double SameInstantSeconds = 2;

    /// <summary>
    /// Returns a UTC timestamp. Unspecified values are treated as UTC, matching Jellyfin storage.
    /// </summary>
    /// <param name="value">Timestamp to normalize.</param>
    /// <returns>UTC timestamp.</returns>
    public static DateTime Normalize(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
    }

    /// <summary>
    /// Compares two timestamps within <see cref="SameInstantSeconds"/>.
    /// </summary>
    /// <param name="left">First timestamp.</param>
    /// <param name="right">Second timestamp.</param>
    /// <returns><see langword="true"/> when they are the same instant for this plugin.</returns>
    public static bool Same(DateTime left, DateTime right)
    {
        return Math.Abs((Normalize(left) - Normalize(right)).TotalSeconds) <= SameInstantSeconds;
    }
}
