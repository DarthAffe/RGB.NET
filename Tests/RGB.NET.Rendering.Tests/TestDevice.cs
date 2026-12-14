using System;
using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Rendering.Tests;

internal sealed class TestDeviceInfo : IRGBDeviceInfo
{
    public RGBDeviceType DeviceType => RGBDeviceType.Unknown;
    public string DeviceName => "Test Device";
    public string Manufacturer => "Test";
    public string Model => "Test";
}

internal sealed class TestQueue(DeviceUpdateLoop loop) : UpdateQueue<int>(loop)
{
    protected override UpdateResult Update(in UpdateBatch<int> batch) => UpdateResult.Ok;
}

/// <summary>
/// A device whose queue sits on a stopped loop, it is never written. Tests render with <see cref="UpdateFlags.SkipCommit"/> and read the requested colors.
/// </summary>
internal sealed class TestDevice : RGBDevice<TestDeviceInfo, int>
{
    private TestDevice(DeviceUpdateLoop loop, string hardwareKey)
        : base(new DeviceId("Test", hardwareKey), new TestDeviceInfo(), new TestQueue(loop))
    { }

    /// <summary>
    /// Creates a device with the specified number of LEDs in a row, 10 wide and 10 high unless set, starting at Keyboard_Escape.
    /// </summary>
    public static TestDevice CreateRow(int ledCount, string hardwareKey = "test", float ledHeight = 10)
    {
        DeviceUpdateLoop loop = new("Test");
        loop.StopAsync();

        TestDevice device = new(loop, hardwareKey);
        device.ConfigureLeds(leds =>
        {
            for (int i = 0; i < ledCount; i++)
                leds.Add(LedId.Keyboard_Escape + i, new Point(i * 10, 0), new Size(10, ledHeight));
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

/// <summary>
/// A brush filling every target with its color and remembering what it was rendered with.
/// </summary>
internal sealed class RecordingBrush(Color color) : Brush
{
    public Rectangle Area { get; private set; }
    public List<(Led Led, Rectangle Rectangle)> Targets { get; } = [];
    public Rectangle[] NormalizedRectangles { get; private set; } = [];
    public int AdvanceCount { get; private set; }
    public bool Throw { get; set; }

    protected override void AdvanceCore(in FrameTime time) => AdvanceCount++;

    protected override void RenderCore(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> results)
    {
        if (Throw) throw new InvalidOperationException("Test");

        Area = context.Area;
        NormalizedRectangles = context.NormalizedRectangles.ToArray();
        Targets.Clear();
        foreach (RenderTarget target in targets)
            Targets.Add((target.Led, target.Rectangle));

        results.Fill(color);
    }
}
