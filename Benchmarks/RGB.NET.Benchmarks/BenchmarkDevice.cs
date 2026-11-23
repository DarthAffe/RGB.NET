using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Benchmarks;

/// <summary>
/// A device with a row of LEDs whose queue stages into a stopped loop, so only the frame is measured and nothing is written.
/// </summary>
internal sealed class BenchmarkDevice : RGBDevice<BenchmarkDevice.Info, int>, IDisposable
{
    #region Properties & Fields

    private readonly int _ledCount;
    private readonly DeviceUpdateLoop _loop;

    #endregion

    #region Constructors

    private BenchmarkDevice(int ledCount, string hardwareKey, DeviceUpdateLoop loop)
        : base(new DeviceId("Benchmark", hardwareKey), new Info(), new BenchmarkQueue(loop))
    {
        this._ledCount = ledCount;
        this._loop = loop;
    }

    #endregion

    #region Methods

    public static BenchmarkDevice Create(int ledCount, string hardwareKey)
    {
        DeviceUpdateLoop loop = new("Benchmark");
        loop.StopAsync().GetAwaiter().GetResult();

        BenchmarkDevice device = new(ledCount, hardwareKey, loop);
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

    #endregion

    #region Types

    internal sealed class Info : IRGBDeviceInfo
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

    private sealed class BenchmarkQueue(DeviceUpdateLoop loop) : UpdateQueue<int>(loop)
    {
        protected override UpdateResult Update(in UpdateBatch<int> batch) => UpdateResult.Ok;
    }

    #endregion
}
