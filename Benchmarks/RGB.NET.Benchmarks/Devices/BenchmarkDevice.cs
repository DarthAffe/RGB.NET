using System;
using RGB.NET.Core;

namespace RGB.NET.Benchmarks.Devices;

public sealed class BenchmarkDevice : AbstractRGBDevice<BenchmarkDeviceInfo>, IUnknownDevice
{
    #region Constants

    public const int LEDS_PER_ROW = 10;
    public const float LED_SIZE = 10;

    #endregion

    #region Constructors

    public BenchmarkDevice(string name, int ledCount)
        : base(new BenchmarkDeviceInfo(name), new BenchmarkUpdateQueue())
    {
        for (int i = 0; i < ledCount; i++)
            AddLed(LedId.Custom1 + i, new Point((i % LEDS_PER_ROW) * LED_SIZE, (i / LEDS_PER_ROW) * LED_SIZE), new Size(LED_SIZE));
    }

    #endregion
}

public sealed class BenchmarkDeviceInfo(string name) : IRGBDeviceInfo
{
    #region Properties & Fields

    public RGBDeviceType DeviceType => RGBDeviceType.Unknown;
    public string DeviceName { get; } = name;
    public string Manufacturer => "RGB.NET";
    public string Model => "Benchmark";
    public object? LayoutMetadata { get; set; }

    #endregion
}

public sealed class BenchmarkUpdateQueue() : UpdateQueue(new DeviceUpdateTrigger())
{
    #region Methods

    public void Take() => OnUpdate(null, CustomUpdateData.Empty);

    protected override bool Update(ReadOnlySpan<(object key, Color color)> dataSet) => true;

    #endregion
}
