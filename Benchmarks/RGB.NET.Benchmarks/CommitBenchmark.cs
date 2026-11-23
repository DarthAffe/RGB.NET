using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using BenchmarkDotNet.Attributes;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Benchmarks;

[MemoryDiagnoser]
public class CommitBenchmark
{
    #region Properties & Fields

    private BenchmarkDevice _device = null!;
    private Color[] _colorsA = [];
    private Color[] _colorsB = [];
    private bool _toggle;

    [Params(100, 1000)]
    public int LedCount { get; set; }

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        _device = BenchmarkDevice.Create(LedCount);
        _colorsA = new Color[LedCount];
        _colorsB = new Color[LedCount];
        for (int i = 0; i < LedCount; i++)
        {
            _colorsA[i] = Color.FromRgb((byte)i, (byte)(i * 2), (byte)(i * 3));
            _colorsB[i] = Color.FromRgb((byte)(i * 3), (byte)i, (byte)(i * 2));
        }

        _device.Submit(_colorsA);
        _device.Commit(false);
    }

    [GlobalSetup(Target = nameof(AllChangeWithCorrection))]
    public void SetupWithCorrection()
    {
        Setup();
        _device.ColorCorrections.Add(new HalfBrightness());
    }

    [GlobalCleanup]
    public void Cleanup() => _device.Dispose();

    [Benchmark]
    public void Static() => _device.Commit(false);

    [Benchmark]
    public void AllChange()
    {
        _toggle = !_toggle;
        _device.Submit(_toggle ? _colorsB : _colorsA);
        _device.Commit(false);
    }

    [Benchmark]
    public void AllChangeWithCorrection() => AllChange();

    [Benchmark]
    public void Flush() => _device.Commit(true);

    #endregion

    #region Types

    private sealed class HalfBrightness : IColorCorrection
    {
        public void Apply(Span<Color> colors) => colors.Multiply(0.5f);
    }

    private sealed class BenchmarkDeviceInfo : IRGBDeviceInfo
    {
        public RGBDeviceType DeviceType => RGBDeviceType.Unknown;
        public string DeviceName => "Benchmark Device";
        public string Manufacturer => "Benchmark";
        public string Model => "Benchmark";
    }

    private sealed class BenchmarkProvider : IRGBDeviceProvider
    {
        public List<IRGBDevice> DeviceList { get; } = [];
        public IReadOnlyList<IRGBDevice> Devices => DeviceList;

        public event EventHandler<DevicesChangedEventArgs>? DevicesChanged
        {
            add { }
            remove { }
        }

        public void Dispose() { }
    }

    // stages into a stopped loop, so only the commit is measured
    private sealed class BenchmarkQueue(DeviceUpdateLoop loop) : UpdateQueue<int>(loop)
    {
        protected override UpdateResult Update(in UpdateBatch<int> batch) => UpdateResult.Ok;
    }

    private sealed class BenchmarkDevice : RGBDevice<BenchmarkDeviceInfo, int>, IDisposable
    {
        private readonly int _ledCount;
        private readonly DeviceUpdateLoop _loop;

        private BenchmarkDevice(int ledCount, DeviceUpdateLoop loop)
            : base(new DeviceId("Benchmark", "commit"), new BenchmarkDeviceInfo(), new BenchmarkQueue(loop))
        {
            this._ledCount = ledCount;
            this._loop = loop;
        }

        public static BenchmarkDevice Create(int ledCount)
        {
            DeviceUpdateLoop loop = new("Benchmark");
            loop.StopAsync().GetAwaiter().GetResult();

            BenchmarkDevice device = new(ledCount, loop);
            BenchmarkProvider provider = new();
            provider.DeviceList.Add(device);
            device.Provider = provider;
            device.Initialize();
            return device;
        }

        protected override void InitializeLeds(LedCollection.Builder leds)
        {
            for (int i = 0; i < _ledCount; i++)
                leds.Add(LedId.Custom1 + i, new Point(i * 10, 0), new Size(10, 10));
        }

        protected override bool TryResolveKey(LedId id, [MaybeNullWhen(false)] out int key)
        {
            key = (int)id;
            return true;
        }

        public void Dispose()
        {
            Queue.Dispose();
            _loop.Dispose();
        }
    }

    #endregion
}
