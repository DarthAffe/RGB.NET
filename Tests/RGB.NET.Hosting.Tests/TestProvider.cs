using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Hosting.Tests;

/// <summary>
/// A service resolved from the container, recording the sessions of all <see cref="TestProvider"/>s.
/// </summary>
internal sealed class CallLog
{
    public ConcurrentQueue<string> Calls { get; } = new();
}

internal sealed class TestProviderOptions : RGBDeviceProviderOptions
{
    public string Label { get; set; } = "Test";
    public int Number { get; set; }

    // Not bound, it runs when the session connects
    public Func<TestProvider, CancellationToken, Task> Connect { get; set; }

    // Not bound, it runs when the session disconnects
    public Func<TestProvider, Task> Disconnect { get; set; }
}

internal sealed record TestDescriptor(DeviceId Id) : DeviceDescriptor(Id, RGBDeviceType.Unknown, "Test", "Test");

/// <summary>
/// A provider without devices. Its session connects through <see cref="TestProviderOptions.Connect"/> and is recorded in the <see cref="CallLog"/>.
/// </summary>
internal sealed class TestProvider(TestProviderOptions options = null, ILoggerFactory loggerFactory = null, CallLog log = null)
    : RGBDeviceProvider<TestProviderOptions, TestDescriptor>(options?.Label ?? "Test", options ?? new TestProviderOptions(), loggerFactory)
{
    public TestProviderOptions CurrentOptions => Options;
    public ILoggerFactory LoggerFactory { get; } = loggerFactory;
    public CallLog Log { get; } = log;

    protected override async ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        Log?.Calls.Enqueue($"connect {Options.Label}");
        if (Options.Connect != null)
            await Options.Connect(this, cancellationToken);
    }

    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        Log?.Calls.Enqueue($"disconnect {Options.Label}");
        if (Options.Disconnect != null)
            await Options.Disconnect(this);
    }

    protected override IDeviceWatcher<TestDescriptor> CreateWatcher() => new StaticWatcher<TestDescriptor>([]);

    protected override RGBDevice CreateDevice(TestDescriptor descriptor) => throw new NotSupportedException();
}

internal sealed class TestLoggerProvider : ILoggerProvider, ILogger
{
    public ConcurrentQueue<(int EventId, LogLevel Level, string Message)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        => Entries.Enqueue((eventId.Id, logLevel, formatter(state, exception)));

    public void Dispose() { }
}
