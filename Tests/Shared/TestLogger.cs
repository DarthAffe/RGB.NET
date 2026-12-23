using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Tests;

/// <summary>
/// A logger factory whose loggers keep the entries, so tests can check what was logged.
/// </summary>
internal sealed class TestLogger : ILogger, ILoggerFactory
{
    public ConcurrentQueue<(int EventId, LogLevel Level, string Message, Exception Exception)> Entries { get; } = new();

    /// <summary>
    /// Gets the entries that are at least errors as text, to show them if there should not be any.
    /// </summary>
    public ImmutableArray<string> Errors => [.. Entries.Where(x => x.Level >= LogLevel.Error).Select(x => $"{x.EventId}: {x.Message} {x.Exception}")];

    /// <summary>
    /// Gets or sets what is called with the id of every logged event, on the thread that logs it.
    /// </summary>
    public Action<int> Logged { get; set; }

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
    {
        Entries.Enqueue((eventId.Id, logLevel, formatter(state, exception), exception));
        Logged?.Invoke(eventId.Id);
    }

    public int Count(int eventId) => Entries.Count(x => x.EventId == eventId);

    public ILogger CreateLogger(string categoryName) => this;

    public void AddProvider(ILoggerProvider provider) { }

    public void Dispose() { }
}
