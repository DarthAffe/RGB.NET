using System;
using System.Collections.Concurrent;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core.Tests;

internal sealed class TestLogger : ILogger
{
    public ConcurrentQueue<(int EventId, LogLevel Level, Exception Exception)> Entries { get; } = new();

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        => Entries.Enqueue((eventId.Id, logLevel, exception));

    public int Count(int eventId) => Entries.Count(x => x.EventId == eventId);
}
