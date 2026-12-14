using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.PlayStation;

/// <summary>
/// Contains the HID-definitions for PlayStation controllers.
/// </summary>
/// <remarks>
/// The provider data is the type of the controller, it decides the report format and the LEDs.
/// </remarks>
public static class PlayStationDeviceDefinitions
{
    #region Constants

    /// <summary>
    /// The HID vendor id of Sony.
    /// </summary>
    public const int VENDOR_ID = 0x054C;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the definitions of all known PlayStation controllers.
    /// </summary>
    public static HidDeviceDefinitions<PlayStationControllerType> Default { get; } = new(
    [
        new(VENDOR_ID, 0x05C4, RGBDeviceType.GameController, "DualShock 4", PlayStationControllerType.DualShock4), // v1
        new(VENDOR_ID, 0x09CC, RGBDeviceType.GameController, "DualShock 4", PlayStationControllerType.DualShock4), // v2
        new(VENDOR_ID, 0x0BA0, RGBDeviceType.GameController, "DualShock 4", PlayStationControllerType.DualShock4), // Wireless adapter
        new(VENDOR_ID, 0x0CE6, RGBDeviceType.GameController, "DualSense", PlayStationControllerType.DualSense),
        new(VENDOR_ID, 0x0DF2, RGBDeviceType.GameController, "DualSense Edge", PlayStationControllerType.DualSenseEdge),
    ]);

    #endregion
}
