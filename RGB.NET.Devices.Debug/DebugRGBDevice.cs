using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Layout;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc />
/// <summary>
/// Represents a simulated device built from a layout.
/// </summary>
public sealed class DebugRGBDevice : RGBDevice<DebugRGBDeviceInfo, LedId>
{
    #region Properties & Fields

    /// <summary>
    /// Gets the layout this device is built from.
    /// </summary>
    public DeviceLayout Layout { get; }

    #endregion

    #region Constructors

    internal DebugRGBDevice(DebugDeviceDescriptor descriptor, string deviceName, DebugDeviceUpdateQueue queue)
        : base(descriptor.Id, new DebugRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this.Layout = descriptor.Layout;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        if ((Layout.Width > 0) && (Layout.Height > 0))
            Size = new Size(Layout.Width, Layout.Height);
        LayoutMetadata = Layout.CustomData;

        foreach (LedLayout ledLayout in Layout.Leds)
        {
            if (ledLayout.LedId is not LedId id) continue;

            Point location = new(ledLayout.X, ledLayout.Y);
            Size size = new(ledLayout.Width, ledLayout.Height);

            // a LED listed twice gets the placement of its last entry
            Led? led = leds[id];
            if (led != null)
            {
                led.Location = location;
                led.Size = size;
            }
            else
                led = leds.Add(id, location, size);

            led.Shape = ledLayout.Shape;
            led.ShapeData = ledLayout.ShapeData;
            led.LayoutMetadata = ledLayout.CustomData;
        }
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out LedId key)
    {
        key = id;
        return true;
    }

    #endregion
}
