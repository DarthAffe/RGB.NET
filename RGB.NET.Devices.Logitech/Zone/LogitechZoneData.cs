using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the data of a device the SDK drives zone by zone.
/// </summary>
/// <param name="LedMapping">The mapping of the leds to the zones of the SDK.</param>
/// <param name="ZoneType">The device type the SDK addresses the zones with.</param>
/// <param name="Zones">The number of zones of the device.</param>
/// <param name="ZoneOffset">The first zone of the device, the zones before it are not used.</param>
public sealed record LogitechZoneData(LedMapping<int> LedMapping, LogitechDeviceType ZoneType, int Zones, int ZoneOffset = 0) : LogitechDeviceData
{
    #region Methods

    /// <summary>
    /// Checks whether the specified zone is one of the zones of the device.
    /// </summary>
    /// <param name="zone">The zone to check.</param>
    /// <returns><c>true</c> if the zone is used by the device; otherwise, <c>false</c>.</returns>
    internal bool IsZone(int zone) => (zone >= ZoneOffset) && (zone < (ZoneOffset + Zones));

    /// <summary>
    /// Gets the leds of the zones of the device in the order of the zones.
    /// </summary>
    /// <returns>The leds.</returns>
    internal IEnumerable<LedId> GetLedIds()
    {
        for (int zone = ZoneOffset; zone < (ZoneOffset + Zones); zone++)
            if (LedMapping.TryGetValue(zone, out LedId id))
                yield return id;
    }

    #endregion
}
