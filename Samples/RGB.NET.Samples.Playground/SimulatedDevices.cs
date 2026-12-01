using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Layout;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Contains the layouts of the devices simulated by the debug provider.
/// </summary>
internal static class SimulatedDevices
{
    #region Methods

    public static DeviceLayout Keyboard() => Create(RGBDeviceType.Keyboard, "Keyboard", LedId.Keyboard_Custom1, 6, 18, 19, Shape.Rectangle);

    public static DeviceLayout Mouse() => Create(RGBDeviceType.Mouse, "Mouse", LedId.Mouse1, 4, 2, 15, Shape.Circle);

    public static DeviceLayout Strip() => Create(RGBDeviceType.LedStripe, "LED Strip", LedId.LedStripe1, 1, 40, 8, Shape.Circle);

    private static DeviceLayout Create(RGBDeviceType type, string model, LedId firstLed, int rows, int columns, float ledSize, Shape shape)
    {
        ImmutableArray<LedLayout>.Builder leds = ImmutableArray.CreateBuilder<LedLayout>(rows * columns);
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
                leds.Add(new LedLayout
                {
                    Id = (firstLed + leds.Count).ToString(),
                    Shape = shape,
                    X = column * ledSize,
                    Y = row * ledSize,
                    Width = ledSize,
                    Height = ledSize
                });

        return new DeviceLayout
        {
            Vendor = "Simulated",
            Model = model,
            Type = type,
            Width = columns * ledSize,
            Height = rows * ledSize,
            Leds = leds.MoveToImmutable()
        };
    }

    #endregion
}
