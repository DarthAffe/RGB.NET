using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.LIFX;

/// <inheritdoc cref="RGBDevice{LifxRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a LIFX-device.
/// </summary>
/// <remarks>
/// Every zone is a LED. Strips are laid out from the zone closest to the controller, the tiles of a matrix are placed as set in the LIFX app.
/// </remarks>
public sealed class LifxRGBDevice : RGBDevice<LifxRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly LedId _firstLed;

    /// <summary>
    /// Gets the zones the queue of the device was built for.
    /// </summary>
    internal LifxZones Zones { get; }

    #endregion

    #region Constructors

    internal LifxRGBDevice(LifxDeviceDescriptor descriptor, string deviceName, LifxUpdateQueue queue)
        : base(descriptor.Id, new LifxRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this.Zones = descriptor.Zones;
        this._firstLed = LifxDeviceDescriptor.GetFirstLedId(descriptor.ZoneLayout);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        Size size = new(LifxTile.ZONE_SIZE, LifxTile.ZONE_SIZE);
        if (Zones.Layout == LifxZoneLayout.Matrix)
        {
            Point[] locations = LifxTile.GetLocations(Zones.Tiles);
            for (int i = 0; i < locations.Length; i++)
                leds.Add(_firstLed + i, locations[i], size);
        }
        else
        {
            for (int i = 0; i < Zones.ZoneCount; i++)
                leds.Add(_firstLed + i, new Point(i * LifxTile.ZONE_SIZE, 0), size);
        }
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = id - _firstLed;
        return (key >= 0) && (key < Zones.ZoneCount);
    }

    #endregion
}
