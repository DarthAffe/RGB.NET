using HidSharp;

namespace RGB.NET.HID;

/// <summary>
/// Represents a connected HID-device of a known vendor that is not part of the definitions.
/// </summary>
/// <param name="Device">One of the HID-interfaces of the device. For a detection by LampArray it is the interface describing it.</param>
/// <param name="ProductName">The product name the device reports, read from the first interface that answers. <c>null</c> if no interface does.</param>
public sealed record HidUnknownDevice(HidDevice Device, string? ProductName)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the vendor id of the device.
    /// </summary>
    public int VendorId => Device.VendorID;

    /// <summary>
    /// Gets the product id of the device.
    /// </summary>
    public int ProductId => Device.ProductID;

    #endregion
}
