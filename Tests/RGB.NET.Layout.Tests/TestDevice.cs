using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Layout.Tests;

internal sealed class TestDeviceInfo : IKeyboardDeviceInfo
{
    public RGBDeviceType DeviceType { get; init; } = RGBDeviceType.Keyboard;
    public string DeviceName { get; init; } = "Test Device";
    public string Manufacturer { get; init; } = "Test";
    public string Model { get; init; } = "Test";
    public KeyboardLayoutType Layout { get; init; }
    public string LogicalLayout { get; init; }
    public UsbId? UsbId { get; init; }
}

internal sealed class TestQueue(DeviceUpdateLoop loop) : UpdateQueue<int>(loop)
{
    protected override UpdateResult Update(in UpdateBatch<int> batch) => UpdateResult.Ok;
}

/// <summary>
/// A device whose queue sits on a stopped loop, it is never written.
/// </summary>
internal sealed class TestDevice : RGBDevice<TestDeviceInfo, int>
{
    private TestDevice(DeviceUpdateLoop loop, TestDeviceInfo info, string hardwareKey)
        : base(new DeviceId("Test", hardwareKey), info, new TestQueue(loop))
    { }

    /// <summary>
    /// Creates a device with the specified LEDs in a row, 10x10 each.
    /// </summary>
    public static TestDevice Create(params LedId[] ids) => Create(new TestDeviceInfo(), "test", ids);

    /// <summary>
    /// Creates a device with the specified info, id and LEDs in a row, 10x10 each.
    /// </summary>
    public static TestDevice Create(TestDeviceInfo info, string hardwareKey, params LedId[] ids)
    {
        DeviceUpdateLoop loop = new("Test");
        loop.StopAsync();

        TestDevice device = new(loop, info, hardwareKey);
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
