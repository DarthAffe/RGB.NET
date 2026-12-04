using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc cref="RGBDevice{NanoleafRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a Nanoleaf-device.
/// </summary>
/// <remarks>
/// Every lit panel is a LED, <see cref="LedId.Custom1"/> is the panel with the lowest id.
/// The LEDs have the outline of their panel, Lines, Elements Hexagon Corners, 4D Lightstrips and shapes newer than the provider are circles.
/// </remarks>
public sealed class NanoleafRGBDevice : RGBDevice<NanoleafRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly ImmutableArray<NanoleafPanel> _panels;

    #endregion

    #region Constructors

    internal NanoleafRGBDevice(NanoleafDeviceDescriptor descriptor, string deviceName, NanoleafUpdateQueue queue)
        : base(descriptor.Id, new NanoleafRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._panels = descriptor.Panels;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < _panels.Length; i++)
        {
            NanoleafPanel panel = _panels[i];

            Led led = leds.Add(LedId.Custom1 + i, panel.Location, panel.Size);
            led.Shape = panel.Shape;
            led.ShapeData = panel.ShapeData;
        }
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = id - LedId.Custom1;
        return (key >= 0) && (key < _panels.Length);
    }

    #endregion
}
