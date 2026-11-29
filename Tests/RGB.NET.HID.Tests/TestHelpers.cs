using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID.Tests;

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

    private Task<bool> MoveNext() => _pending ??= _enumerator.MoveNextAsync().AsTask();

    public async Task<string[]> NextSnapshotAsync()
    {
        try
        {
            Assert.IsTrue(await MoveNext().WaitAsync(TIMEOUT), "The enumeration completed.");
        }
        finally
        {
            _pending = null;
        }

        return [.. Assert.IsInstanceOfType<DeviceEvent<TestDescriptor>.Snapshot>(_enumerator.Current).Present.Select(x => x.Key)];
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

internal static class TestTime
{
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Waits until the condition is met. The wall clock only bounds the wait.
    /// </summary>
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow + TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException();

            await Task.Delay(1);
        }
    }
}

internal sealed class TestLogger : ILogger
{
    public ConcurrentQueue<(int EventId, LogLevel Level, Exception Exception)> Entries { get; } = new();

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        => Entries.Enqueue((eventId.Id, logLevel, exception));
}
