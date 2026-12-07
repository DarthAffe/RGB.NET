using RGB.NET.Core;

namespace RGB.NET.HID;

/// <summary>
/// Represents the data used to define a HID-device.
/// </summary>
/// <typeparam name="TData">The type of the provider-specific data added to the HID-device.</typeparam>
/// <param name="VendorId">The vendor id of the HID-device.</param>
/// <param name="ProductId">The product id of the HID-device.</param>
/// <param name="DeviceType">The type of the device.</param>
/// <param name="Model">The model name of the device.</param>
/// <param name="ProviderData">Some provider-specific data attached to the device, for example the led mapping the provider uses for it.</param>
public sealed record HidDeviceDefinition<TData>(int VendorId, int ProductId, RGBDeviceType DeviceType, string Model, TData ProviderData)
{
    /// <summary>
    /// Gets the USB id of the HID-device, or <c>null</c> if the ids are outside of the range of a USB id.
    /// </summary>
    public UsbId? UsbId => RGB.NET.Core.UsbId.From(VendorId, ProductId);
}
