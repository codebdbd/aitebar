using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace AiteBar.IptvPlayer;

[SupportedOSPlatform("windows")]
internal sealed class IptvBackgroundRefreshCoordinator
{
    private readonly AppSettingsService _settingsService;
    private readonly TimeSpan _refreshInterval;
    private readonly Func<HashSet<string>?, bool, CancellationToken, Task> _refreshWork;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private int _started;

    public IptvBackgroundRefreshCoordinator(
        AppSettingsService settingsService,
        TimeSpan? refreshInterval = null,
        Func<HashSet<string>?, bool, CancellationToken, Task>? refreshOverride = null)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _refreshInterval = refreshInterval ?? TimeSpan.FromMinutes(1);
        _refreshWork = refreshOverride ?? RefreshSourcesCoreAsync;
    }

    public bool IsStarted => Volatile.Read(ref _started) == 1;

    public void Start(CancellationToken token)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(_refreshInterval);
            try
            {
                await RefreshAsync(null, initializeMissing: true, token).ConfigureAwait(false);
                while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    await RefreshAsync(null, initializeMissing: false, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        });
    }

    public Task QueueSourcesAsync(HashSet<string> sourceIds, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sourceIds);
        if (sourceIds.Count == 0)
        {
            return Task.CompletedTask;
        }

        return Task.Run(() => RefreshAsync(sourceIds, initializeMissing: false, token));
    }

    internal async Task RefreshAsync(HashSet<string>? sourceIds, bool initializeMissing, CancellationToken token)
    {
        try
        {
            await _refreshGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await _refreshWork(sourceIds, initializeMissing, token).ConfigureAwait(false);
            }
            finally
            {
                _refreshGate.Release();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Logger.Log(ex);
        }
    }

    private async Task RefreshSourcesCoreAsync(HashSet<string>? sourceIds, bool initializeMissing, CancellationToken token)
    {
        var settings = _settingsService.Settings.Iptv;
        if (sourceIds is null && !initializeMissing && !settings.AutoUpdateEnabled)
        {
            return;
        }

        var store = new IptvPlayerStore();
        if (initializeMissing)
        {
            store.ProtectLegacyFiles();
        }

        using var service = new IptvPlaylistService(store);
        bool autoUpdate = sourceIds is null && service.IsAutoUpdateDue(settings);
        var sources = settings.Sources.Where(source => source.IsEnabled &&
            (sourceIds?.Contains(source.Id) == true ||
                (autoUpdate && source.Kind == IptvSourceKind.Url) ||
                (initializeMissing && (store.LoadCache(source.Id) is not { } cache ||
                    cache.SourceHash != source.ContentRevision)))).ToList();
        if (sources.Count == 0)
        {
            return;
        }

        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            await service.RefreshSourceAsync(source, token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();

        _settingsService.UpdateSettings(current =>
        {
            var refreshedSources = sources.ToDictionary(source => source.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var source in current.Iptv.Sources)
            {
                if (!refreshedSources.TryGetValue(source.Id, out var refreshed) ||
                    source.ContentRevision != refreshed.ContentRevision)
                {
                    continue;
                }

                source.LastRefreshedUtc = refreshed.LastRefreshedUtc;
                source.LastStatus = refreshed.LastStatus;
                source.LastErrorMessage = refreshed.LastErrorMessage;
                source.ChannelCount = refreshed.ChannelCount;
            }
            if (autoUpdate && sources.Any(source => source.Kind == IptvSourceKind.Url))
            {
                current.Iptv.LastAutoUpdateUtc = DateTime.UtcNow;
            }
        });
        await _settingsService.SaveAsync().ConfigureAwait(false);
    }
}
