using System;
using System.Collections.Concurrent;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// A logger factory whose loggers keep the entries, so tests can check what was logged.
/// </summary>
internal sealed class TestLogger : ILogger, ILoggerFactory
{
    public ConcurrentQueue<(int EventId, LogLevel Level, Exception Exception)> Entries { get; } = new();

    /// <summary>
    /// Gets or sets what is called with the id of every logged event, on the thread that logs it.
    /// </summary>
    public Action<int> Logged { get; set; }

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
    {
        Entries.Enqueue((eventId.Id, logLevel, exception));
        Logged?.Invoke(eventId.Id);
    }

    public int Count(int eventId) => Entries.Count(x => x.EventId == eventId);

    public ILogger CreateLogger(string categoryName) => this;

    public void AddProvider(ILoggerProvider provider) { }

    public void Dispose() { }
}
