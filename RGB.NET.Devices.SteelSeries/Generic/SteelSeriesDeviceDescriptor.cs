using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.SteelSeries;

/// <inheritdoc />
/// <summary>
/// Represents the description of a SteelSeries-device.
/// </summary>
/// <remarks>
/// The GameSense API drives every device of a device type at once, so the device type is the hardware key and there is at most one device per device type.
/// </remarks>
public sealed record SteelSeriesDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the device type the GameSense API addresses the device with.
    /// </summary>
    public SteelSeriesDeviceType SteelSeriesDeviceType { get; }

    /// <summary>
    /// Gets the mapping of the leds to the zones of the device.
    /// </summary>
    public LedMapping<SteelSeriesLedId> LedMapping { get; }

    #endregion

    #region Constructors

    internal SteelSeriesDeviceDescriptor(string provider, HidDeviceDefinition<SteelSeriesDeviceData> definition)
        : base(new DeviceId(provider, definition.ProviderData.DeviceType.ToString()), definition.DeviceType, "SteelSeries", definition.Model)
    {
        this.SteelSeriesDeviceType = definition.ProviderData.DeviceType;
        this.LedMapping = definition.ProviderData.LedMapping;

        // a device of the same device type with other leds, like a headset instead of a mouse, gets a new device
        LedSignature = LedSetSignature.From([.. LedMapping.LedIds]);
    }

    #endregion
}
