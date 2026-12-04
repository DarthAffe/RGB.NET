namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the configuration of a LIFX-device.
/// </summary>
/// <param name="address">The host name or IPv4 address of the device, optionally with its port, for example "lifx-desk.local" or "192.168.0.42:56700".</param>
/// <param name="manufacturer">The manufacturer the device is shown with. If <c>null</c> "LIFX" is used.</param>
/// <param name="model">The model the device is shown with. If <c>null</c> the label set in the LIFX app is used.</param>
public sealed class LifxDeviceDefinition(string address, string? manufacturer = null, string? model = null)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IPv4 address of the device, optionally with its port.
    /// </summary>
    public string Address { get; } = address;

    /// <summary>
    /// Gets the manufacturer the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> "LIFX" is used.
    /// </remarks>
    public string? Manufacturer { get; } = manufacturer;

    /// <summary>
    /// Gets the model the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the label set in the LIFX app is used.
    /// </remarks>
    public string? Model { get; } = model;

    #endregion
}
