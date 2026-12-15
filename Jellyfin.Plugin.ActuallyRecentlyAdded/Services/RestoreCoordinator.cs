using System.Threading.Channels;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.ActuallyRecentlyAdded.Core;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Services;

/// <summary>
/// Applies ledger decisions on a single worker so library events and date writes cannot deadlock.
/// </summary>
public sealed class RestoreCoordinator : IAsyncDisposable
{
    private const int ActivityLimit = 50;

    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<RestoreCoordinator> _logger;
    private readonly Channel<LibraryWork> _channel = Channel.CreateUnbounded<LibraryWork>(new UnboundedChannelOptions
    {
        SingleReader = true,
    });

    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _worker;
    private LedgerDocument? _document;
    private LedgerStore? _store;
    private bool _dirty;
    private volatile LedgerSnapshot _snapshot = LedgerSnapshot.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestoreCoordinator"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="logger">Logger.</param>
    public RestoreCoordinator(ILibraryManager libraryManager, ILogger<RestoreCoordinator> logger)
    {
        _libraryManager = libraryManager;
        _logger = logger;
        _worker = Task.Run(() => WorkerAsync(_stopping.Token));
    }

    /// <summary>
    /// Gets the latest ledger counts. Configuration is read separately so dashboard edits show up immediately.
    /// </summary>
    public LedgerSnapshot Snapshot => _snapshot;

    /// <summary>
    /// Queues an added or updated item.
    /// </summary>
    /// <param name="item">Library item.</param>
    /// <param name="parent">Parent from the library event.</param>
    /// <param name="manualEdit"><see langword="true"/> when the user edited metadata.</param>
    public void EnqueueItem(BaseItem item, BaseItem? parent, bool manualEdit)
    {
        ArgumentNullException.ThrowIfNull(item);
        TryEnqueue(new LibraryWork
        {
            Kind = WorkKind.Item,
            Item = item,
            Parent = parent,
            ManualEdit = manualEdit,
        });
    }

    /// <summary>
    /// Queues a removed item.
    /// </summary>
    /// <param name="item">Removed library item.</param>
    public void EnqueueRemoved(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        TryEnqueue(new LibraryWork
        {
            Kind = WorkKind.Removed,
            Item = item,
        });
    }

    /// <summary>
    /// Runs a full reconcile, or the first snapshot when the ledger has not been seeded.
    /// </summary>
    /// <param name="progress">Optional progress reporter. Values are 0 through 100.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many dates were written back.</returns>
    public Task<ReconcileReport> ReconcileAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        return EnqueueAndWait(WorkKind.Reconcile, progress, cancellationToken);
    }

    /// <summary>
    /// Seeds the ledger once. Later calls do nothing.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reconcile report.</returns>
    public Task<ReconcileReport> EnsureBaselineAsync(CancellationToken cancellationToken)
    {
        return EnqueueAndWait(WorkKind.Baseline, progress: null, cancellationToken);
    }

    /// <summary>
    /// Drops the ledger and records whatever dates Jellyfin has right now.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reconcile report.</returns>
    public Task<ReconcileReport> ResetAsync(CancellationToken cancellationToken)
    {
        return EnqueueAndWait(WorkKind.Reset, progress: null, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        await _stopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await _worker.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _stopping.Dispose();
    }

    private Task<ReconcileReport> EnqueueAndWait(WorkKind kind, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource<ReconcileReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!TryEnqueue(new LibraryWork
        {
            Kind = kind,
            Progress = progress,
            Done = done,
            CancellationToken = cancellationToken,
        }))
        {
            done.TrySetException(new InvalidOperationException("Actually Recently Added is shutting down."));
        }

        return done.Task;
    }

    private bool TryEnqueue(LibraryWork work)
    {
        if (_channel.Writer.TryWrite(work))
        {
            return true;
        }

        _logger.LogWarning("Dropped a library event because Actually Recently Added is shutting down");
        return false;
    }

    private async Task WorkerAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var work in _channel.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                ReconcileReport? report = null;
                try
                {
                    report = work.Kind switch
                    {
                        WorkKind.Item => await ProcessItemAsync(work).ConfigureAwait(false),
                        WorkKind.Removed => ProcessRemoved(work),
                        WorkKind.Reconcile => await ProcessReconcileAsync(work, reset: false).ConfigureAwait(false),
                        WorkKind.Reset => await ProcessReconcileAsync(work, reset: true).ConfigureAwait(false),
                        WorkKind.Baseline => await ProcessBaselineAsync(work).ConfigureAwait(false),
                        _ => new ReconcileReport { Message = "Ignored." },
                    };
                }
                catch (OperationCanceledException)
                {
                    work.Done?.TrySetCanceled(work.CancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Actually Recently Added failed while handling {Kind}", work.Kind);
                    work.Done?.TrySetException(ex);
                }
                finally
                {
                    Flush(force: false);
                    PublishSnapshot();
                }

                if (report is not null)
                {
                    work.Done?.TrySetResult(report);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task<ReconcileReport> ProcessBaselineAsync(LibraryWork work)
    {
        if (!IsEnabled(out var disabled))
        {
            return disabled;
        }

        var document = LoadDocument();
        if (document.BaselineSeeded)
        {
            return new ReconcileReport { Message = "Library snapshot already exists." };
        }

        return await ProcessReconcileAsync(work, reset: false).ConfigureAwait(false);
    }

    private async Task<ReconcileReport> ProcessReconcileAsync(LibraryWork work, bool reset)
    {
        if (!IsEnabled(out var disabled))
        {
            return disabled;
        }

        var document = LoadDocument();
        var now = DateTime.UtcNow;
        if (reset)
        {
            document.Entries.Clear();
            document.BaselineSeeded = false;
            PushActivity(document, "Reset", "Ledger", "Current Jellyfin dates were snapshotted. Earlier history was discarded.", now);
            _logger.LogInformation("Actually Recently Added ledger was reset. Current dates will be snapshotted.");
        }

        var restored = await PassAsync(document, work.Progress, work.CancellationToken).ConfigureAwait(false);
        document.BaselineSeeded = true;
        document.LastReconcileUtc = DateTime.UtcNow;
        _dirty = true;
        Flush(force: true);
        var message = restored == 0
            ? "Snapshot is current. No dates needed to be restored."
            : $"Restored {restored} added date{(restored == 1 ? string.Empty : "s")}.";
        _logger.LogInformation(
            "Actually Recently Added reconcile finished. Tracked {Count} items and restored {Restored} dates.",
            document.Entries.Count,
            restored);
        return new ReconcileReport { Restored = restored, Message = message };
    }

    private async Task<ReconcileReport> ProcessItemAsync(LibraryWork work)
    {
        if (!IsEnabled(out _))
        {
            return new ReconcileReport { Disabled = true };
        }

        if (work.Item is null)
        {
            return new ReconcileReport();
        }

        var document = LoadDocument();
        var restored = await ApplyItemAsync(document, work.Item, work.Parent, work.ManualEdit, work.CancellationToken).ConfigureAwait(false);
        Flush(force: false);
        return new ReconcileReport { Restored = restored ? 1 : 0 };
    }

    private ReconcileReport ProcessRemoved(LibraryWork work)
    {
        if (!IsEnabled(out _) || work.Item is null)
        {
            return new ReconcileReport();
        }

        var document = LoadDocument();
        var removed = LedgerEditor.MarkRemoved(document.Entries, work.Item.Id, DateTime.UtcNow);
        if (removed is null)
        {
            return new ReconcileReport();
        }

        _dirty = true;
        Flush(force: false);
        _logger.LogInformation(
            "Recorded removal of {Name}. A replacement file can still keep {Date}.",
            removed.DisplayName,
            Plugin.FormatUtc(removed.OriginalDateCreatedUtc));
        return new ReconcileReport();
    }

    private async Task<int> PassAsync(LedgerDocument document, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var items = new List<BaseItem>();
        var configuration = CurrentConfiguration();
        if (configuration.TrackMovies)
        {
            items.AddRange(ListItems(BaseItemKind.Movie));
        }

        if (configuration.TrackEpisodes)
        {
            items.AddRange(ListItems(BaseItemKind.Episode));
        }

        var restored = 0;
        var seriesDates = new Dictionary<Guid, (Guid EpisodeId, DateTime DateUtc)>();
        for (var index = 0; index < items.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = items[index];
            try
            {
                if (await ApplyItemAsync(document, item, parent: null, manualEdit: false, cancellationToken, seriesDates).ConfigureAwait(false))
                {
                    restored++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Failed to reconcile {Name}", item.Name);
            }

            if (items.Count > 0)
            {
                progress?.Report((index + 1) * 80d / items.Count);
            }
        }

        await UpdateSeriesDatesAsync(seriesDates, cancellationToken).ConfigureAwait(false);
        progress?.Report(100);
        return restored;
    }

    private async Task<bool> ApplyItemAsync(
        LedgerDocument document,
        BaseItem item,
        BaseItem? parent,
        bool manualEdit,
        CancellationToken cancellationToken,
        Dictionary<Guid, (Guid EpisodeId, DateTime DateUtc)>? seriesDates = null)
    {
        var plugin = Plugin.Instance ?? throw new InvalidOperationException("Actually Recently Added is not loaded.");
        var snapshot = MediaSnapshotFactory.TryCreate(item, parent, plugin.Configuration, plugin.GetExcludedLibraryIds());
        if (snapshot is null)
        {
            return false;
        }

        LedgerEntry? previous = null;
        var previousKeys = 0;
        foreach (var entry in document.Entries)
        {
            if (entry.LastKnownItemId == snapshot.ItemId)
            {
                previous = entry;
                previousKeys = entry.Keys.Count;
                break;
            }
        }

        var result = LedgerEditor.Apply(
            document.Entries,
            snapshot,
            new ApplyContext(DateTime.UtcNow, plugin.GetGraceWindowDays(), manualEdit));
        if (result.Action != DateAction.Keep
            || result.ItemDateChanged
            || previous is null
            || !ReferenceEquals(previous, result.Entry)
            || result.Entry.Keys.Count != previousKeys)
        {
            _dirty = true;
        }

        if (result.Action == DateAction.AdoptNew)
        {
            PushActivity(
                document,
                "Adopted",
                snapshot.DisplayName,
                "The edited added date is now the one this item will keep.",
                DateTime.UtcNow);
            _logger.LogInformation("Adopted a new added date for {Name}: {Date}", snapshot.DisplayName, Plugin.FormatUtc(result.Entry.OriginalDateCreatedUtc));
            RememberSeries(seriesDates, snapshot, result.Entry.OriginalDateCreatedUtc);
            if (seriesDates is null && snapshot.SeriesId is Guid adoptedSeriesId)
            {
                await UpdateSeriesDatesAsync(
                    new Dictionary<Guid, (Guid EpisodeId, DateTime DateUtc)>
                    {
                        [adoptedSeriesId] = (snapshot.ItemId, result.Entry.OriginalDateCreatedUtc),
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            return false;
        }

        if (!result.ItemDateChanged)
        {
            return false;
        }

        var wrote = await WriteDateAsync(item, parent, result.Entry.OriginalDateCreatedUtc, cancellationToken).ConfigureAwait(false);
        if (!wrote)
        {
            return false;
        }

        document.RestorationCount++;
        PushActivity(
            document,
            "Restored",
            snapshot.DisplayName,
            $"Put the added date back to {Plugin.FormatUtc(result.Entry.OriginalDateCreatedUtc)}.",
            DateTime.UtcNow);
        _logger.LogInformation(
            "Restored {Name} to {Original}. The replacement file had been dated {Replacement}.",
            snapshot.DisplayName,
            Plugin.FormatUtc(result.Entry.OriginalDateCreatedUtc),
            Plugin.FormatUtc(snapshot.DateCreatedUtc));
        RememberSeries(seriesDates, snapshot, result.Entry.OriginalDateCreatedUtc);
        if (seriesDates is null && snapshot.SeriesId is Guid seriesId)
        {
            await UpdateSeriesDatesAsync(
                new Dictionary<Guid, (Guid EpisodeId, DateTime DateUtc)>
                {
                    [seriesId] = (snapshot.ItemId, result.Entry.OriginalDateCreatedUtc),
                },
                cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private static void RememberSeries(
        Dictionary<Guid, (Guid EpisodeId, DateTime DateUtc)>? seriesDates,
        MediaSnapshot snapshot,
        DateTime dateUtc)
    {
        if (seriesDates is null || snapshot.SeriesId is not Guid seriesId)
        {
            return;
        }

        seriesDates[seriesId] = (snapshot.ItemId, dateUtc);
    }

    private async Task<bool> WriteDateAsync(BaseItem item, BaseItem? parent, DateTime originalUtc, CancellationToken cancellationToken)
    {
        var owner = parent ?? SafeParent(item);
        if (owner is null)
        {
            _logger.LogWarning("Could not restore {Name} because Jellyfin did not provide a parent item", item.Name);
            return false;
        }

        var previous = item.DateCreated;
        item.DateCreated = DateTime.SpecifyKind(UtcTime.Normalize(originalUtc), DateTimeKind.Utc);
        try
        {
            await _libraryManager.UpdateItemAsync(item, owner, ItemUpdateType.MetadataImport, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch
        {
            item.DateCreated = previous;
            throw;
        }
    }

    private async Task UpdateSeriesDatesAsync(
        Dictionary<Guid, (Guid EpisodeId, DateTime DateUtc)> seriesDates,
        CancellationToken cancellationToken)
    {
        if (seriesDates.Count == 0 || Plugin.Instance?.Configuration.UpdateSeriesDates != true)
        {
            return;
        }

        foreach (var pair in seriesDates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await UpdateSeriesDateAsync(pair.Key, pair.Value.EpisodeId, pair.Value.DateUtc, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Failed to update the series added date for {SeriesId}", pair.Key);
            }
        }
    }

    private async Task UpdateSeriesDateAsync(Guid seriesId, Guid episodeId, DateTime episodeDateUtc, CancellationToken cancellationToken)
    {
        if (_libraryManager.GetItemById(seriesId) is not Series series)
        {
            return;
        }

        var episodes = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Episode],
            AncestorIds = [seriesId],
            Recursive = true,
            IsVirtualItem = false,
        });

        DateTime? latest = null;
        foreach (var episode in episodes)
        {
            if (episode.IsVirtualItem)
            {
                continue;
            }

            var date = episode.Id == episodeId
                ? UtcTime.Normalize(episodeDateUtc)
                : UtcTime.Normalize(episode.DateCreated);
            if (latest is null || date > latest)
            {
                latest = date;
            }
        }

        if (latest is null)
        {
            return;
        }

        if (series.DateLastMediaAdded is DateTime current && UtcTime.Same(current, latest.Value))
        {
            return;
        }

        var parent = SafeParent(series);
        if (parent is null)
        {
            _logger.LogWarning("Could not update the series date for {Name} because it has no parent", series.Name);
            return;
        }

        var previous = series.DateLastMediaAdded;
        series.DateLastMediaAdded = DateTime.SpecifyKind(latest.Value, DateTimeKind.Utc);
        try
        {
            await _libraryManager.UpdateItemAsync(series, parent, ItemUpdateType.MetadataImport, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Set {Name} last-added date to {Date}", series.Name, Plugin.FormatUtc(latest.Value));
        }
        catch
        {
            series.DateLastMediaAdded = previous;
            throw;
        }
    }

    private List<BaseItem> ListItems(BaseItemKind kind)
    {
        return _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [kind],
            Recursive = true,
            IsVirtualItem = false,
        }).ToList();
    }

    private static BaseItem? SafeParent(BaseItem item)
    {
        try
        {
            return item.GetParent();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static PluginConfiguration CurrentConfiguration()
    {
        return Plugin.Instance?.Configuration ?? throw new InvalidOperationException("Actually Recently Added is not loaded.");
    }

    private static bool IsEnabled(out ReconcileReport disabled)
    {
        if (Plugin.Instance?.Configuration.IsEnabled == true)
        {
            disabled = new ReconcileReport();
            return true;
        }

        disabled = new ReconcileReport
        {
            Disabled = true,
            Message = "Actually Recently Added is disabled.",
        };
        return false;
    }

    private LedgerDocument LoadDocument()
    {
        if (_document is not null)
        {
            return _document;
        }

        var plugin = Plugin.Instance ?? throw new InvalidOperationException("Actually Recently Added is not loaded.");
        Directory.CreateDirectory(plugin.DataFolderPath);
        _store = new LedgerStore(Path.Combine(plugin.DataFolderPath, "ledger.json"));
        _document = _store.Load();
        _logger.LogInformation("Loaded Actually Recently Added ledger with {Count} items from {Path}", _document.Entries.Count, _store.Path);
        return _document;
    }

    private void Flush(bool force)
    {
        if (!_dirty || _document is null || _store is null)
        {
            return;
        }

        if (!force && _channel.Reader.TryPeek(out _))
        {
            return;
        }

        _store.Save(_document);
        _dirty = false;
    }

    private void PublishSnapshot()
    {
        if (_document is null)
        {
            return;
        }

        var movies = 0;
        var episodes = 0;
        foreach (var entry in _document.Entries)
        {
            if (entry.Kind == MediaKind.Movie)
            {
                movies++;
            }
            else if (entry.Kind == MediaKind.Episode)
            {
                episodes++;
            }
        }

        _snapshot = new LedgerSnapshot
        {
            BaselineSeeded = _document.BaselineSeeded,
            TrackedMovies = movies,
            TrackedEpisodes = episodes,
            RestorationCount = _document.RestorationCount,
            LastReconcileUtc = _document.LastReconcileUtc,
            RecentActivity = _document.RecentActivity.Take(ActivityLimit).ToList(),
        };
    }

    private static void PushActivity(LedgerDocument document, string action, string name, string detail, DateTime utcNow)
    {
        document.RecentActivity.Insert(0, new ActivityEntry
        {
            Utc = utcNow,
            Action = action,
            Name = name,
            Detail = detail,
        });
        if (document.RecentActivity.Count > ActivityLimit)
        {
            document.RecentActivity.RemoveRange(ActivityLimit, document.RecentActivity.Count - ActivityLimit);
        }
    }

    private enum WorkKind
    {
        Item,
        Removed,
        Reconcile,
        Reset,
        Baseline,
    }

    private sealed class LibraryWork
    {
        public WorkKind Kind { get; init; }

        public BaseItem? Item { get; init; }

        public BaseItem? Parent { get; init; }

        public bool ManualEdit { get; init; }

        public IProgress<double>? Progress { get; init; }

        public TaskCompletionSource<ReconcileReport>? Done { get; init; }

        public CancellationToken CancellationToken { get; init; }
    }
}
