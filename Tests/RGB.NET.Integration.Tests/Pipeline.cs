using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using HPPH;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using RGB.NET.Core;
using RGB.NET.Devices.Debug;
using RGB.NET.Layout;

namespace RGB.NET.Integration.Tests;

/// <summary>
/// A surface rendering a pattern onto the devices of a Debug provider it owns. Time is fake, writes happen on the real update loop.
/// </summary>
internal sealed class Pipeline : IAsyncDisposable
{
    #region Constants

    public static readonly TimeSpan STEP = TimeSpan.FromMilliseconds(100);

    public static readonly Color RED = new(1f, 1, 0, 0);
    public static readonly Color BLUE = new(1f, 0, 0, 1);
    public static readonly ColorBGRA RED_BGRA = new(0, 0, 255, 255);
    public static readonly ColorBGRA BLUE_BGRA = new(255, 0, 0, 255);

    #endregion

    #region Properties & Fields

    public FakeTimeProvider Time { get; } = new();
    public TestLogger Logger { get; } = new();
    public PatternRenderer Renderer { get; } = new();
    public DebugDeviceProvider Provider { get; }
    public RGBSurface Surface { get; }

    #endregion

    #region Constructors

    public Pipeline(Action<DebugDeviceProviderOptions> configure = null, SurfaceOptions surfaceOptions = null)
    {
        DebugDeviceProviderOptions options = new() { TimeProvider = Time, RecordWrites = true };
        configure?.Invoke(options);

        surfaceOptions ??= new SurfaceOptions();
        surfaceOptions.TimeProvider = Time;

        Provider = new DebugDeviceProvider(options, Logger);
        Surface = new RGBSurface(surfaceOptions, Logger);
        Surface.AddRenderer(Renderer);
    }

    #endregion

    #region Methods

    public Task<ProviderStartResult> StartAsync() => Surface.AddProviderAsync(Provider, options => options.OwnsProvider = true);

    /// <summary>
    /// Renders one frame, the LEDs of every device get the colors of the pattern one after another.
    /// </summary>
    public void Render(params Color[] pattern)
    {
        Renderer.Pattern = pattern;
        Surface.Update();
    }

    public IRGBDevice Device(DeviceId id) => Surface.FindDevice(id);

    public Task WaitForWritesAsync(DeviceId id, int count)
        => TestTime.WaitUntilAsync(() => Provider.GetWrites(id).Length >= count);

    public Task AdvanceUntilAsync(Func<bool> condition) => TestTime.AdvanceUntilAsync(Time, STEP, condition);

    /// <summary>
    /// Records the connection changes of the device.
    /// </summary>
    public static ConcurrentQueue<DeviceConnectionChangedEventArgs> RecordChanges(IRGBDevice device)
    {
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = new();
        device.ConnectionChanged += (_, args) => changes.Enqueue(args);
        return changes;
    }

    /// <summary>
    /// Gets the LEDs of the specified write.
    /// </summary>
    public (int Slot, ColorBGRA Color)[] Write(DeviceId id, int writeNumber)
        => [.. Provider.GetWrites(id).Where(x => x.WriteNumber == writeNumber).Select(x => (x.Slot, x.Color))];

    public static (int Slot, ColorBGRA Color)[] All(int ledCount, ColorBGRA color) => [.. Enumerable.Range(0, ledCount).Select(x => (x, color))];

    public async ValueTask DisposeAsync()
    {
        await Surface.DisposeAsync();

        // Only owned once it was started
        await Provider.DisposeAsync();
    }

    #endregion
}

internal sealed class PatternRenderer : ISurfaceRenderer
{

    private volatile Color[] _pattern = [Pipeline.RED];
    public Color[] Pattern
    {
        get => _pattern;
        set => _pattern = value;
    }

    public int Order => 0;

    public void Render(in FrameContext context)
    {
        Color[] pattern = _pattern;
        foreach (IRGBDevice device in context.Devices)
        {
            Span<Color> colors = context.GetColors(device);
            for (int i = 0; i < colors.Length; i++)
                colors[i] = pattern[i % pattern.Length];
        }
    }
}

internal static class Layouts
{
    public static DeviceLayout Keyboard(int ledCount = 3)
        => new()
           {
               Vendor = "Test",
               Model = "Keyboard",
               Type = RGBDeviceType.Keyboard,
               Leds = [.. Enumerable.Range(0, ledCount).Select(i => new LedLayout { Id = $"Custom{i + 1}", X = i * 10, Width = 10, Height = 10 })]
           };

    public static DeviceLayout Mouse()
        => new()
           {
               Vendor = "Test",
               Model = "Mouse",
               Type = RGBDeviceType.Mouse,
               Leds = [new LedLayout { Id = "Mouse1", Width = 10, Height = 10 }]
           };
}

internal sealed class TestLogger : ILogger, ILoggerFactory
{
    public ConcurrentQueue<(int EventId, LogLevel Level, string Message, Exception Exception)> Entries { get; } = new();

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        => Entries.Enqueue((eventId.Id, logLevel, formatter(state, exception), exception));

    public int Count(int eventId) => Entries.Count(x => x.EventId == eventId);

    public ImmutableArray<string> Errors => [.. Entries.Where(x => x.Level >= LogLevel.Error).Select(x => $"{x.EventId}: {x.Message} {x.Exception}")];

    public ILogger CreateLogger(string categoryName) => this;

    public void AddProvider(ILoggerProvider provider) { }

    public void Dispose() { }
}
