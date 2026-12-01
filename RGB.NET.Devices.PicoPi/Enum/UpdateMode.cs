namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Contains the ways the colors are sent to a Pico.
/// </summary>
public enum UpdateMode
{
    /// <summary>
    /// The bulk-interface if it can be opened, the HID-interface otherwise.
    /// </summary>
    Auto = 0x00,

    /// <summary>
    /// The HID-interface. It needs no driver, but carries only one report of 63 bytes per millisecond.
    /// </summary>
    Hid = 0x01,

    /// <summary>
    /// The bulk-interface. Windows binds WinUSB to it for firmware v2, libusb has to be available to the application.
    /// </summary>
    Bulk = 0x02,
}
