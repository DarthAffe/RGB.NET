using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.Logitech;

/// <summary>
/// Contains the HID-definitions for Logitech-devices.
/// </summary>
public static class LogitechDeviceDefinitions
{
    #region Constants

    /// <summary>
    /// The HID vendor id of Logitech.
    /// </summary>
    public const int VENDOR_ID = 0x046D;

    private static readonly LogitechPerKeyData PER_KEY = new(LedMappings.PerKey);
    private static readonly LogitechPerDeviceData PER_DEVICE = new(LedMappings.Device);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the definitions of all known wired Logitech-devices.
    /// </summary>
    /// <remarks>
    /// Some receivers are defined as the device they come with, they are asked for their wireless devices as well.
    /// </remarks>
    public static HidDeviceDefinitions<LogitechDeviceData> Default { get; } = new(
    [
        // Per key
        new(VENDOR_ID, 0xC32B, RGBDeviceType.Keyboard, "G910", PER_KEY),
        new(VENDOR_ID, 0xC330, RGBDeviceType.Keyboard, "G410", PER_KEY),
        new(VENDOR_ID, 0xC331, RGBDeviceType.Keyboard, "G810", PER_KEY),
        new(VENDOR_ID, 0xC335, RGBDeviceType.Keyboard, "G910v2", PER_KEY),
        new(VENDOR_ID, 0xC337, RGBDeviceType.Keyboard, "G810", PER_KEY),
        new(VENDOR_ID, 0xC339, RGBDeviceType.Keyboard, "Pro", PER_KEY),
        new(VENDOR_ID, 0xC33C, RGBDeviceType.Keyboard, "G513", PER_KEY),
        new(VENDOR_ID, 0xC33E, RGBDeviceType.Keyboard, "G915", PER_KEY),
        new(VENDOR_ID, 0xC33F, RGBDeviceType.Keyboard, "G815", PER_KEY),
        new(VENDOR_ID, 0xC342, RGBDeviceType.Keyboard, "G512", PER_KEY),
        new(VENDOR_ID, 0xC343, RGBDeviceType.Keyboard, "G915 TKL", PER_KEY),
        new(VENDOR_ID, 0xC541, RGBDeviceType.Keyboard, "G915", PER_KEY),
        new(VENDOR_ID, 0xC359, RGBDeviceType.Keyboard, "G915 X", PER_KEY),
        new(VENDOR_ID, 0xC547, RGBDeviceType.Keyboard, "G915 X TKL", PER_KEY),
        new(VENDOR_ID, 0xC358, RGBDeviceType.Keyboard, "G515", PER_KEY),
        new(VENDOR_ID, 0xC363, RGBDeviceType.Keyboard, "G515 Rapid TKL", PER_KEY),
        new(VENDOR_ID, 0xC35B, RGBDeviceType.Keyboard, "G Pro X TKL Rapid", PER_KEY),

        //non-rgb
        new(VENDOR_ID, 0xC333, RGBDeviceType.Keyboard, "G610", PER_KEY),
        new(VENDOR_ID, 0xC338, RGBDeviceType.Keyboard, "G610", PER_KEY),

        // Zones
        new(VENDOR_ID, 0xC336, RGBDeviceType.Keyboard, "G213", Zones(LogitechDeviceType.Keyboard, 5)),

        new(VENDOR_ID, 0xC092, RGBDeviceType.Mouse, "G203 Lightsync", Zones(LogitechDeviceType.Mouse, 1)),
        new(VENDOR_ID, 0xC09D, RGBDeviceType.Mouse, "G102 Lightsync", Zones(LogitechDeviceType.Mouse, 1)),
        new(VENDOR_ID, 0xC080, RGBDeviceType.Mouse, "G303", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC081, RGBDeviceType.Mouse, "G900", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC082, RGBDeviceType.Mouse, "G403", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC083, RGBDeviceType.Mouse, "G403", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC084, RGBDeviceType.Mouse, "G203", Zones(LogitechDeviceType.Mouse, 1)),
        new(VENDOR_ID, 0xC085, RGBDeviceType.Mouse, "G Pro", Zones(LogitechDeviceType.Mouse, 1)),
        new(VENDOR_ID, 0xC086, RGBDeviceType.Mouse, "G903", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC087, RGBDeviceType.Mouse, "G703", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC088, RGBDeviceType.Mouse, "G Pro Wireless", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC08B, RGBDeviceType.Mouse, "G502 HERO", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC08C, RGBDeviceType.Mouse, "G Pro Hero", Zones(LogitechDeviceType.Mouse, 1, 1)),
        new(VENDOR_ID, 0xC08D, RGBDeviceType.Mouse, "G502 Lightspeed", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC095, RGBDeviceType.Mouse, "G502 X Plus", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC08F, RGBDeviceType.Mouse, "G403 HERO", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC090, RGBDeviceType.Mouse, "G703 Lightspeed", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC091, RGBDeviceType.Mouse, "G903 Lightspeed", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0xC332, RGBDeviceType.Mouse, "G502", Zones(LogitechDeviceType.Mouse, 2)),

        //G633 and G635 are wired headsets.
        new(VENDOR_ID, 0x0A5C, RGBDeviceType.Headset, "G633", Zones(LogitechDeviceType.Headset, 2)),
        new(VENDOR_ID, 0x0A89, RGBDeviceType.Headset, "G635", Zones(LogitechDeviceType.Headset, 2)),

        //The other ones are wireless only. These PIDs correpond to the dongles.
        new(VENDOR_ID, 0x0A5B, RGBDeviceType.Headset, "G933", Zones(LogitechDeviceType.Headset, 2)),
        new(VENDOR_ID, 0x0A87, RGBDeviceType.Headset, "G935", Zones(LogitechDeviceType.Headset, 2)),

        new(VENDOR_ID, 0x0A78, RGBDeviceType.Speaker, "G560", Zones(LogitechDeviceType.Speaker, 4)),

        // Per device
        new(VENDOR_ID, 0xC228, RGBDeviceType.Keyboard, "G19", PER_DEVICE),
        new(VENDOR_ID, 0xC229, RGBDeviceType.Keyboard, "G19s", PER_DEVICE),
        new(VENDOR_ID, 0xC24A, RGBDeviceType.Mouse, "G600", PER_DEVICE),
        new(VENDOR_ID, 0xC246, RGBDeviceType.Mouse, "G300s", PER_DEVICE),
        new(VENDOR_ID, 0xC22D, RGBDeviceType.Keyboard, "G510", PER_DEVICE),
        new(VENDOR_ID, 0xC22E, RGBDeviceType.Keyboard, "G510s", PER_DEVICE),
        new(VENDOR_ID, 0xC21C, RGBDeviceType.Keypad, "G13", PER_DEVICE),
        new(VENDOR_ID, 0xC22B, RGBDeviceType.Keyboard, "G110", PER_DEVICE),
        new(VENDOR_ID, 0xC24D, RGBDeviceType.Keyboard, "G710+", PER_DEVICE),
        new(VENDOR_ID, 0xC248, RGBDeviceType.Keyboard, "G105", PER_DEVICE),
        new(VENDOR_ID, 0xC222, RGBDeviceType.Keyboard, "G15", PER_DEVICE),
        new(VENDOR_ID, 0xC225, RGBDeviceType.Keyboard, "G11", PER_DEVICE),
        new(VENDOR_ID, 0x0AB5, RGBDeviceType.Headset, "G733", PER_DEVICE),
        new(VENDOR_ID, 0x0AFE, RGBDeviceType.Headset, "G733", PER_DEVICE),
        new(VENDOR_ID, 0x0B1F, RGBDeviceType.Headset, "G733", PER_DEVICE),
        new(VENDOR_ID, 0xC53A, RGBDeviceType.Mousepad, "POWERPLAY", PER_DEVICE),
    ]);

    /// <summary>
    /// Gets the definitions of all known wireless Logitech-devices. Their product id is the one their Lightspeed receiver reports for them.
    /// </summary>
    public static HidDeviceDefinitions<LogitechDeviceData> Wireless { get; } = new(
    [
        // Per key
        new(VENDOR_ID, 0x407C, RGBDeviceType.Keyboard, "G915", PER_KEY),
        new(VENDOR_ID, 0x408E, RGBDeviceType.Keyboard, "G915 TKL", PER_KEY),
        new(VENDOR_ID, 0xC232, RGBDeviceType.Keyboard, "G915 TKL", PER_KEY),

        // Zones
        new(VENDOR_ID, 0x4053, RGBDeviceType.Mouse, "G900", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0x405D, RGBDeviceType.Mouse, "G403", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0x4067, RGBDeviceType.Mouse, "G903", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0x4070, RGBDeviceType.Mouse, "G703", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0x4079, RGBDeviceType.Mouse, "G Pro Wireless", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0x407F, RGBDeviceType.Mouse, "G502 Lightspeed", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0x4086, RGBDeviceType.Mouse, "G703 Lightspeed", Zones(LogitechDeviceType.Mouse, 2)),
        new(VENDOR_ID, 0x4087, RGBDeviceType.Mouse, "G903 Lightspeed", Zones(LogitechDeviceType.Mouse, 2)),

        // Per device
        new(VENDOR_ID, 0x405F, RGBDeviceType.Mousepad, "POWERPLAY", PER_DEVICE),
    ]);

    /// <summary>
    /// Gets the product ids of all known Lightspeed receivers.
    /// </summary>
    public static ImmutableArray<int> Receivers { get; } = [0xC539, 0xC53A, 0xC541, 0xC545, 0xC547, 0xC54D];

    #endregion

    #region Methods

    private static LogitechZoneData Zones(LogitechDeviceType zoneType, int zones, int zoneOffset = 0)
        => new(GetZoneMapping(zoneType), zoneType, zones, zoneOffset);

    private static LedMapping<int> GetZoneMapping(LogitechDeviceType zoneType)
        => zoneType switch
        {
            LogitechDeviceType.Keyboard => LedMappings.ZoneKeyboard,
            LogitechDeviceType.Mouse => LedMappings.ZoneMouse,
            LogitechDeviceType.Headset => LedMappings.ZoneHeadset,
            LogitechDeviceType.Mousemat => LedMappings.ZoneMousepad,
            _ => LedMappings.ZoneSpeaker
        };

    #endregion
}
