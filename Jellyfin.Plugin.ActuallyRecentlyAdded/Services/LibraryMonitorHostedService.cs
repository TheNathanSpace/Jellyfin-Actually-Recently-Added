using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActuallyRecentlyAdded.Services;

/// <summary>
/// Subscribes to library changes and records the first snapshot once Jellyfin has started.
/// </summary>
public sealed class LibraryMonitorHostedService : IHostedService, IDisposable
{
    private readonly RestoreCoordinator _coordinator;
    private readonly ILibraryManager _libraryManager;
    private readonly IServerApplicationHost _applicationHost;
    private readonly ILogger<LibraryMonitorHostedService> _logger;
    private readonly CancellationTokenSource _stopping = new();
    private readonly EventHandler<BasePluginConfiguration> _configurationChanged;
    private Task? _startup;
    private bool _configurationHooked;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryMonitorHostedService"/> class.
    /// </summary>
    /// <param name="coordinator">Restore coordinator.</param>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="applicationHost">Server host.</param>
    /// <param name="logger">Logger.</param>
    public LibraryMonitorHostedService(
        RestoreCoordinator coordinator,
        ILibraryManager libraryManager,
        IServerApplicationHost applicationHost,
        ILogger<LibraryMonitorHostedService> logger)
    {
        _coordinator = coordinator;
        _libraryManager = libraryManager;
        _applicationHost = applicationHost;
        _logger = logger;
        _configurationChanged = OnConfigurationChanged;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded += OnItemAdded;
        _libraryManager.ItemUpdated += OnItemUpdated;
        _libraryManager.ItemRemoved += OnItemRemoved;
        _startup = Task.Run(() => StartupAsync(_stopping.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded -= OnItemAdded;
        _libraryManager.ItemUpdated -= OnItemUpdated;
        _libraryManager.ItemRemoved -= OnItemRemoved;
        if (_configurationHooked && Plugin.Instance is Plugin plugin)
        {
            plugin.ConfigurationChanged = (EventHandler<BasePluginConfiguration>?)Delegate.Remove(
                plugin.ConfigurationChanged,
                _configurationChanged);
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        if (_startup is not null)
        {
            try
            {
                await _startup.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _stopping.Dispose();
    }

    private async Task StartupAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var plugin = Plugin.Instance;
            if (plugin is not null && _applicationHost.CoreStartupHasCompleted)
            {
                try
                {
                    _ = _libraryManager.RootFolder;
                    if (!_configurationHooked)
                    {
                        plugin.ConfigurationChanged = (EventHandler<BasePluginConfiguration>?)Delegate.Combine(
                            plugin.ConfigurationChanged,
                            _configurationChanged);
                        _configurationHooked = true;
                    }

                    if (plugin.Configuration.IsEnabled)
                    {
                        var report = await _coordinator.EnsureBaselineAsync(cancellationToken).ConfigureAwait(false);
                        _logger.LogInformation("Actually Recently Added startup snapshot: {Message}", report.Message);
                    }
                    else
                    {
                        _logger.LogInformation("Actually Recently Added is disabled. Library changes will not be tracked until it is enabled.");
                    }

                    return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Library is not ready for the Actually Recently Added snapshot yet");
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration configuration)
    {
        if (Plugin.Instance?.Configuration.IsEnabled != true)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _coordinator.EnsureBaselineAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to snapshot the library after Actually Recently Added was enabled");
            }
        });
    }

    private void OnItemAdded(object? sender, ItemChangeEventArgs eventArgs)
    {
        if (eventArgs.Item is null)
        {
            return;
        }

        _coordinator.EnqueueItem(eventArgs.Item, eventArgs.Parent, manualEdit: false);
    }

    private void OnItemUpdated(object? sender, ItemChangeEventArgs eventArgs)
    {
        if (eventArgs.Item is null)
        {
            return;
        }

        var manualEdit = eventArgs.UpdateReason.HasFlag(ItemUpdateType.MetadataEdit);
        _coordinator.EnqueueItem(eventArgs.Item, eventArgs.Parent, manualEdit);
    }

    private void OnItemRemoved(object? sender, ItemChangeEventArgs eventArgs)
    {
        if (eventArgs.Item is null)
        {
            return;
        }

        _coordinator.EnqueueRemoved(eventArgs.Item);
    }
}
