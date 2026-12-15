using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Core;

/// <summary>
/// Loads and saves <see cref="LedgerDocument"/> as JSON.
/// Callers serialize access. A failed load throws so a corrupt file is not replaced with an empty ledger.
/// </summary>
public sealed class LedgerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string _path;

    /// <summary>
    /// Initializes a new instance of the <see cref="LedgerStore"/> class.
    /// </summary>
    /// <param name="path">Full path to <c>ledger.json</c>.</param>
    public LedgerStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    /// <summary>
    /// Gets the ledger path.
    /// </summary>
    public string Path => _path;

    /// <summary>
    /// Loads the ledger. A missing file returns an empty document.
    /// </summary>
    /// <returns>The ledger document.</returns>
    /// <exception cref="InvalidDataException">The file exists but is not a ledger document.</exception>
    public LedgerDocument Load()
    {
        if (!File.Exists(_path))
        {
            return new LedgerDocument();
        }

        try
        {
            var json = File.ReadAllText(_path);
            var document = JsonSerializer.Deserialize<LedgerDocument>(json, JsonOptions);
            if (document is null)
            {
                throw new InvalidDataException($"Ledger file '{_path}' is empty.");
            }

            document.Entries ??= [];
            document.RecentActivity ??= [];
            foreach (var entry in document.Entries)
            {
                entry.Keys ??= [];
                entry.DisplayName ??= string.Empty;
                entry.OriginalDateCreatedUtc = UtcTime.Normalize(entry.OriginalDateCreatedUtc);
            }

            return document;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Ledger file '{_path}' could not be read.", ex);
        }
    }

    /// <summary>
    /// Atomically replaces the ledger file.
    /// </summary>
    /// <param name="document">Document to save.</param>
    public void Save(LedgerDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(document, JsonOptions);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, json);
        File.Move(temporary, _path, overwrite: true);
    }
}
