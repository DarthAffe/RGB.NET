using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.TestDevices;

internal sealed record TestDescriptor(string Key) : DeviceDescriptor(new DeviceId("Test", Key), RGBDeviceType.Unknown, "Test", "Test");

/// <summary>
/// Reads the events of a watcher step by step. Disposing it disposes the watcher first, so a pending read ends.
/// </summary>
internal sealed class WatchReader : IAsyncDisposable
{
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    private readonly IDeviceWatcher<TestDescriptor> _watcher;
    private readonly IAsyncEnumerator<DeviceEvent<TestDescriptor>> _enumerator;
    private Task<bool> _pending;

    public WatchReader(IDeviceWatcher<TestDescriptor> watcher, CancellationToken cancellationToken = default)
    {
        this._watcher = watcher;
        this._enumerator = watcher.WatchAsync(cancellationToken).GetAsyncEnumerator();
    }

    /// <summary>
    /// Gets a bool indicating if the next read is still waiting. Starts the read if needed.
    /// </summary>
    public bool IsPending => !MoveNext().IsCompleted;

    public Task<bool> MoveNext() => _pending ??= _enumerator.MoveNextAsync().AsTask();

    public async Task<DeviceEvent<TestDescriptor>> NextAsync()
    {
        bool hasNext = await Take();
        Assert.IsTrue(hasNext, "The enumeration completed.");
        return _enumerator.Current;
    }

    public async Task<T> NextAsync<T>()
        where T : DeviceEvent<TestDescriptor>
        => Assert.IsInstanceOfType<T>(await NextAsync());

    /// <summary>
    /// Advances the time step by step until the next event arrives.
    /// </summary>
    public async Task<T> NextAsync<T>(FakeTimeProvider time, TimeSpan step)
        where T : DeviceEvent<TestDescriptor>
    {
        Task<bool> read = MoveNext();
        await AdvanceWhileAsync(time, step, () => !read.IsCompleted);
        return await NextAsync<T>();
    }

    /// <summary>
    /// Advances the time step by step until the condition is met and fails if an event arrives before.
    /// </summary>
    public async Task AdvanceUntilAsync(FakeTimeProvider time, TimeSpan step, Func<bool> condition)
    {
        Task<bool> read = MoveNext();
        await AdvanceWhileAsync(time, step, () =>
        {
            Assert.IsFalse(read.IsCompleted, "An unexpected event arrived.");
            return !condition();
        });
    }

    // the watcher may continue on another thread, so this doesn't rely on one step being enough
    private static async Task AdvanceWhileAsync(FakeTimeProvider time, TimeSpan step, Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow + TIMEOUT;
        while (condition())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException();

            time.Advance(step);
            await Task.Delay(1);
        }
    }

    public async Task<bool> CompletesAsync() => !await Take();

    private async Task<bool> Take()
    {
        try
        {
            return await MoveNext().WaitAsync(TIMEOUT);
        }
        finally
        {
            _pending = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _watcher.DisposeAsync();

        if (_pending != null)
            try { await _pending.WaitAsync(TIMEOUT); }
            catch (OperationCanceledException) { }

        await _enumerator.DisposeAsync();
    }
}
