using System.Diagnostics.Metrics;
using System.Linq;
using BenchmarkDotNet.Attributes;
using RGB.NET.Core;
using RGB.NET.Devices.Debug;
using RGB.NET.Layout;

namespace RGB.NET.Benchmarks;

/// <summary>
/// A frame and a write pass in which every LED changes, with and without a listener attached to the RGB.NET meter.
/// </summary>
/// <remarks>
/// The listener drops every measurement, so only the cost of taking them is measured. Both cases have to allocate nothing.
/// </remarks>
[MemoryDiagnoser]
public class MetricsBenchmark
{
    #region Constants

    private const int DEVICE_COUNT = 10;
    private const int LED_COUNT = 100;

    private static readonly DeviceLayout LAYOUT = new()
                                                  {
                                                      Leds = [.. Enumerable.Range(0, LED_COUNT).Select(i => new LedLayout { Id = $"Custom{i + 1}", X = i * 10, Width = 10, Height = 10 })]
                                                  };

    #endregion

    #region Properties & Fields

    private MeterListener? _listener;

    private RGBSurface _surface = null!;
    private BenchmarkDevice _device = null!;

    private Color[] _colorsA = [];
    private Color[] _colorsB = [];
    private bool _toggle;

    [Params(false, true)]
    public bool IsListening { get; set; }

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        if (IsListening)
            _listener = CreateListener();

        _surface = new RGBSurface();

        // Recording allocates on every write
        DebugDeviceProvider provider = new(new DebugProviderOptions { RecordWrites = false });
        for (int i = 0; i < DEVICE_COUNT; i++)
            provider.SimulateArrive(LAYOUT, $"metrics{i}");

        _surface.AddProviderAsync(provider, options => options.OwnsProvider = true).GetAwaiter().GetResult();
        _surface.AlignDevices();
        _surface.AddRenderer(new AlternatingRenderer());
        _surface.Update();

        _device = BenchmarkDevice.Create(LED_COUNT, "metrics");
        _colorsA = new Color[LED_COUNT];
        _colorsB = new Color[LED_COUNT];
        for (int i = 0; i < LED_COUNT; i++)
        {
            _colorsA[i] = Color.FromRgb((byte)i, (byte)(i * 2), (byte)(i * 3));
            _colorsB[i] = Color.FromRgb((byte)(i * 3), (byte)i, (byte)(i * 2));
        }

        _device.Submit(_colorsA);
        _device.Commit(false);
        _device.UpdateQueue.Process(false);
    }

    private static MeterListener CreateListener()
    {
        MeterListener listener = new()
                                 {
                                     InstrumentPublished = (instrument, meterListener) =>
                                     {
                                         if (instrument.Meter.Name == RGBNetMetrics.METER_NAME)
                                             meterListener.EnableMeasurementEvents(instrument);
                                     }
                                 };
        listener.SetMeasurementEventCallback<long>(static (_, _, _, _) => { });
        listener.SetMeasurementEventCallback<double>(static (_, _, _, _) => { });
        listener.Start();
        return listener;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _surface.Dispose();
        _device.Dispose();
        _listener?.Dispose();
    }

    [Benchmark]
    public void Frame() => _surface.Update();

    [Benchmark]
    public void Process()
    {
        _toggle = !_toggle;
        _device.Submit(_toggle ? _colorsB : _colorsA);
        _device.Commit(false);
        _device.UpdateQueue.Process(false);
    }

    #endregion

    #region Types

    private sealed class AlternatingRenderer : ISurfaceRenderer
    {
        private static readonly Color COLOR_A = Color.FromRgb(255, 0, 0);
        private static readonly Color COLOR_B = Color.FromRgb(0, 0, 255);

        public int Order => 0;

        public void Render(in FrameContext context)
        {
            Color color = (context.Time.FrameNumber % 2) == 0 ? COLOR_A : COLOR_B;
            foreach (IRGBDevice device in context.Devices)
                context.GetColors(device).Fill(color);
        }
    }

    #endregion
}
