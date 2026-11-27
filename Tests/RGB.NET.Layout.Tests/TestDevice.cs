using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Layout.Tests;

internal sealed class TestDeviceInfo : IRGBDeviceInfo
{
    public RGBDeviceType DeviceType => RGBDeviceType.Keyboard;
    public string DeviceName => "Test Device";
    public string Manufacturer => "Test";
    public string Model => "Test";
}

internal sealed class TestQueue(DeviceUpdateLoop loop) : UpdateQueue<int>(loop)
{
    protected override UpdateResult Update(in UpdateBatch<int> batch) => UpdateResult.Ok;
}

/// <summary>
/// A device whose queue sits on a stopped loop, it's never written.
/// </summary>
internal sealed class TestDevice : RGBDevice<TestDeviceInfo, int>
{
    private TestDevice(DeviceUpdateLoop loop)
        : base(new DeviceId("Test", "test"), new TestDeviceInfo(), new TestQueue(loop))
    { }

    /// <summary>
    /// Creates a device with the specified LEDs in a row, 10x10 each.
    /// </summary>
    public static TestDevice Create(params LedId[] ids)
    {
        DeviceUpdateLoop loop = new("Test");
        loop.StopAsync();

        TestDevice device = new(loop);
        device.ConfigureLeds(leds =>
        {
            for (int i = 0; i < ids.Length; i++)
                leds.Add(ids[i], new Point(i * 10, 0), new Size(10, 10));
        });
        return device;
    }

    protected override void InitializeLeds(LedCollection.Builder leds) { }

    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = (int)id;
        return true;
    }
}
