using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using RGB.NET.Core;
using WootingRgbSdk;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Wooting-device reported by the Wooting RGB gRPC-service.
/// </summary>
/// <remarks>
/// Devices are identified by their serial number, like "serial:A02B2133W031H00123". Devices without one are told apart by their model and their order.
/// </remarks>
public sealed record WootingGrpcDeviceDescriptor : WootingDeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the id the service uses for the device.
    /// </summary>
    public ulong ServiceId { get; }

    /// <summary>
    /// Gets the serial number of the device, <c>null</c> if the service reported none.
    /// </summary>
    public string? SerialNumber { get; }

    #endregion

    #region Constructors

    private WootingGrpcDeviceDescriptor(string provider, string hardwareKey, RgbGetConnectedDevicesResponse.Types.RgbDevice device)
        : base(new DeviceId(provider, hardwareKey), device.ModelName, (WootingDeviceType)device.DeviceType, (WootingLayoutType)device.LayoutType)
    {
        this.ServiceId = device.Id;
        this.SerialNumber = string.IsNullOrWhiteSpace(device.SerialNumber) ? null : device.SerialNumber;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Describes the specified devices.
    /// </summary>
    /// <remarks>
    /// Devices without a type are not supported by the service and are skipped.
    /// </remarks>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="devices">The devices as reported by the service.</param>
    /// <returns>The descriptions.</returns>
    internal static ImmutableArray<WootingGrpcDeviceDescriptor> Describe(string provider, IEnumerable<RgbGetConnectedDevicesResponse.Types.RgbDevice> devices)
    {
        ImmutableArray<WootingGrpcDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<WootingGrpcDeviceDescriptor>();

        Dictionary<string, int> ordinals = new(StringComparer.Ordinal);
        foreach (RgbGetConnectedDevicesResponse.Types.RgbDevice device in devices)
        {
            if (device.DeviceType == RgbDeviceType.None) continue;

            string key;
            if (!DeviceId.IsValidHardwareKey(device.SerialNumber))
            {
                string model = DeviceId.RemoveControlCharacters(device.ModelName);
                int ordinal = ordinals.GetValueOrDefault(model);
                ordinals[model] = ordinal + 1;
                key = $"model:{model}/{ordinal}";
            }
            else
                key = $"serial:{device.SerialNumber}";

            descriptors.Add(new WootingGrpcDeviceDescriptor(provider, key, device));
        }

        return descriptors.DrainToImmutable();
    }

    #endregion
}
