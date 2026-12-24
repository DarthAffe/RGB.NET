using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Devices.Wooting.Native;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Wooting-device found by the native SDK.
/// </summary>
/// <remarks>
/// The SDK reports no serial numbers, so devices are told apart by their model and their order, like "model:Wooting Two HE/0".
/// </remarks>
public sealed record WootingNativeDeviceDescriptor : WootingDeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the index the SDK uses for the device.
    /// </summary>
    /// <remarks>
    /// It can change in every session.
    /// </remarks>
    public byte DeviceIndex { get; }

    /// <summary>
    /// Gets the session of the SDK the <see cref="DeviceIndex"/> is from.
    /// </summary>
    internal int Session { get; }

    #endregion

    #region Constructors

    private WootingNativeDeviceDescriptor(string provider, string hardwareKey, WootingSdkDevice device, int session)
        : base(new DeviceId(provider, hardwareKey), device.Model, device.DeviceType, device.Layout)
    {
        this.DeviceIndex = device.Index;
        this.Session = session;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Describes the specified devices.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="devices">The devices as reported by the SDK, in the order of their index.</param>
    /// <param name="session">The session of the SDK the devices are from.</param>
    /// <returns>The descriptions.</returns>
    internal static ImmutableArray<WootingNativeDeviceDescriptor> Describe(string provider, IEnumerable<WootingSdkDevice> devices, int session)
    {
        ImmutableArray<WootingNativeDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<WootingNativeDeviceDescriptor>();

        Dictionary<string, int> ordinals = new(StringComparer.Ordinal);
        foreach (WootingSdkDevice device in devices)
        {
            string model = DeviceId.RemoveControlCharacters(device.Model);
            int ordinal = ordinals.GetValueOrDefault(model);
            ordinals[model] = ordinal + 1;

            descriptors.Add(new WootingNativeDeviceDescriptor(provider, $"model:{model}/{ordinal}", device, session));
        }

        return descriptors.DrainToImmutable();
    }

    #endregion
}
