using System;
using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Logitech-device.
/// </summary>
/// <remarks>
/// The SDK drives every device of a kind at once, so the kind is the hardware key and there is at most one device per-key, one per-device and one per zone type.
/// </remarks>
public sealed record LogitechDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the data telling how the SDK drives the device.
    /// </summary>
    public LogitechDeviceData Data { get; }

    #endregion

    #region Constructors

    internal LogitechDeviceDescriptor(string provider, HidDeviceDefinition<LogitechDeviceData> definition)
        : base(new DeviceId(provider, GetHardwareKey(definition.ProviderData)), definition.DeviceType, "Logitech", definition.Model)
    {
        this.Data = definition.ProviderData;

        // a device of the same kind with other leds, like a mouse with another zone count, gets a new device
        LedSignature = LedSetSignature.From([.. GetLedIds(definition.ProviderData)]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the hardware key of the devices driven like the specified data.
    /// </summary>
    /// <param name="data">The data of the device.</param>
    /// <returns>The hardware key.</returns>
    internal static string GetHardwareKey(LogitechDeviceData data)
        => data switch
        {
            LogitechPerKeyData => "PerKey",
            LogitechZoneData zone => $"Zone:{zone.ZoneType}",
            LogitechPerDeviceData => "PerDevice",
            _ => throw new ArgumentException($"The Logitech SDK can't drive devices with '{data?.GetType().Name}'.", nameof(data))
        };

    /// <summary>
    /// Gets the leds of a device with the specified data.
    /// </summary>
    /// <param name="data">The data of the device.</param>
    /// <returns>The leds.</returns>
    internal static IEnumerable<LedId> GetLedIds(LogitechDeviceData data)
        => data switch
        {
            LogitechPerKeyData perKey => perKey.LedMapping.LedIds,
            LogitechZoneData zone => zone.GetLedIds(),
            LogitechPerDeviceData perDevice => perDevice.LedMapping.LedIds,
            _ => []
        };

    #endregion
}
