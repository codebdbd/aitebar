using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AiteBar.IptvPlayer;
using Xunit;

namespace AiteBar.Tests;

public sealed class IptvBackgroundRefreshCoordinatorTests
{
    [Fact]
    public async Task Start_IsIdempotentAndRunsInitialRefreshOnce()
    {
        int calls = 0;
        var initialDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = new IptvBackgroundRefreshCoordinator(
            new AppSettingsService(),
            refreshInterval: TimeSpan.FromMinutes(10),
            refreshOverride: (_, init, _) =>
            {
                if (init && Interlocked.Increment(ref calls) == 1)
                {
                    initialDone.TrySetResult();
                }
                return Task.CompletedTask;
            });

        using var cts = new CancellationTokenSource();
        coordinator.Start(cts.Token);
        coordinator.Start(cts.Token);

        await initialDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        cts.Cancel();

        Assert.True(coordinator.IsStarted);
        Assert.Equal(1, Volatile.Read(ref calls));
    }

    [Fact]
    public async Task QueueSourcesAsync_IgnoresEmptySetAndSerializesConcurrentRefreshes()
    {
        int active = 0;
        int maxActive = 0;
        int calls = 0;
        var coordinator = new IptvBackgroundRefreshCoordinator(
            new AppSettingsService(),
            refreshOverride: async (_, _, _) =>
            {
                int current = Interlocked.Increment(ref active);
                int snapshot;
                do
                {
                    snapshot = Volatile.Read(ref maxActive);
                } while (current > snapshot && Interlocked.CompareExchange(ref maxActive, current, snapshot) != snapshot);

                Interlocked.Increment(ref calls);
                await Task.Delay(30);
                Interlocked.Decrement(ref active);
            });

        await coordinator.QueueSourcesAsync([], CancellationToken.None);
        Assert.Equal(0, calls);

        Task t1 = coordinator.QueueSourcesAsync(["src-1"], CancellationToken.None);
        Task t2 = coordinator.QueueSourcesAsync(["src-2"], CancellationToken.None);
        await Task.WhenAll(t1, t2);

        Assert.Equal(2, calls);
        Assert.Equal(1, maxActive);
    }

    [Fact]
    public async Task RefreshAsync_SwallowsNonCancellationExceptions()
    {
        var coordinator = new IptvBackgroundRefreshCoordinator(
            new AppSettingsService(),
            refreshOverride: (_, _, _) => throw new InvalidOperationException("boom"));

        Exception? recorded = await Record.ExceptionAsync(() =>
            coordinator.RefreshAsync(["src-1"], initializeMissing: false, CancellationToken.None));

        Assert.Null(recorded);
    }
}
