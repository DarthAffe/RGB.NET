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
/// <param name="LedMappingName">The name of the led mapping the provider uses for the device.</param>
/// <param name="ProviderData">Some provider-specific data attached to the device.</param>
public sealed record HidDeviceDefinition<TData>(int VendorId, int ProductId, RGBDeviceType DeviceType, string Model, string LedMappingName, TData ProviderData);
