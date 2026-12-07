namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the description of a device found by a <see cref="IDeviceWatcher{TDescriptor}"/>.
/// </summary>
/// <remarks>
/// Providers derive their own descriptors and add everything they need to create the device.
/// </remarks>
/// <param name="Id">The stable id of the device.</param>
/// <param name="DeviceType">The type of the device.</param>
/// <param name="Manufacturer">The manufacturer of the device.</param>
/// <param name="Model">The model of the device.</param>
public abstract record DeviceDescriptor(DeviceId Id, RGBDeviceType DeviceType, string Manufacturer, string Model)
{
    /// <summary>
    /// Gets the signature of the LEDs of the device, if it is known before the device is created.
    /// </summary>
    /// <remarks>
    /// If a known device returns with a different signature it is replaced instead of being reused.
    /// If it is <c>null</c> the device is always reused.
    /// </remarks>
    public LedSetSignature? LedSignature { get; init; }

    /// <summary>
    /// Gets the USB id of the device, if the provider knows it.
    /// </summary>
    /// <remarks>
    /// A disconnected device whose hardware returns with another USB id is replaced instead of being rebound.
    /// </remarks>
    public UsbId? UsbId { get; init; }
}
