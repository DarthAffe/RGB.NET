using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Contains the HID-definitions for PicoPi-devices.
/// </summary>
public static class PicoPiDeviceDefinitions
{
    #region Constants

    /// <summary>
    /// The vendor id used by the pico-pi firmware.
    /// Registered at https://pid.codes/1209/2812/
    /// </summary>
    public const int VENDOR_ID = 0x1209;

    /// <summary>
    /// The product id used by the pico-pi firmware.
    /// Registered at https://pid.codes/1209/2812/
    /// </summary>
    public const int HID_BULK_CONTROLLER_PID = 0x2812;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the definitions of all known PicoPi-devices.
    /// </summary>
    public static HidDeviceDefinitions<PicoPiDeviceData> Default { get; } = new(
    [
        new(VENDOR_ID, HID_BULK_CONTROLLER_PID, RGBDeviceType.LedStripe, "WS2812B-Controller", new(LedMappings.StripeMapping)),
    ]);

    #endregion
}
