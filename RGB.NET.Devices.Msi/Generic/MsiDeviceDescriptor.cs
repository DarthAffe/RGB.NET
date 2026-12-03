using System;
using System.Collections.Generic;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc />
/// <summary>
/// Represents the description of a MSI-device.
/// </summary>
/// <remarks>
/// The SDK addresses every device by its type and reports each type once, so the hardware key is the type, like "type:MSI_MB".
/// </remarks>
public sealed record MsiDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the type the SDK uses for the device, like "MSI_MB".
    /// </summary>
    public string MsiDeviceType { get; }

    /// <summary>
    /// Gets the number of LEDs of the device.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets the id of the first LED.
    /// </summary>
    /// <remarks>
    /// The SDK index of a LED is its offset to it.
    /// </remarks>
    internal LedId FirstLed { get; }

    /// <summary>
    /// Gets the size of a single LED.
    /// </summary>
    internal Size LedSize { get; }

    #endregion

    #region Constructors

    private MsiDeviceDescriptor(string provider, MsiSdkDevice device, DeviceKind kind)
        : base(new DeviceId(provider, $"type:{device.Type}"), kind.DeviceType, "MSI", kind.Model)
    {
        this.MsiDeviceType = device.Type;
        this.LedCount = device.LedCount;
        this.FirstLed = kind.FirstLed;
        this.LedSize = kind.LedSize;

        LedSignature = LedSetSignature.From([.. Enumerable.Range(0, LedCount).Select(i => FirstLed + i)]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Describes the specified SDK-devices.
    /// </summary>
    /// <remarks>
    /// Devices of unknown types, without LEDs or with a type reported before are skipped.
    /// </remarks>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="devices">The devices as reported by the SDK.</param>
    /// <returns>The descriptions.</returns>
    internal static IEnumerable<MsiDeviceDescriptor> Describe(string provider, IEnumerable<MsiSdkDevice> devices)
    {
        HashSet<string> types = new(StringComparer.Ordinal);
        foreach (MsiSdkDevice device in devices)
        {
            if (device.LedCount <= 0) continue;

            DeviceKind? kind = GetKind(device.Type);
            if ((kind == null) || !types.Add(device.Type)) continue;

            yield return new MsiDeviceDescriptor(provider, device, kind);
        }
    }

    /// <summary>
    /// Gets the kind of device the specified SDK type describes.
    /// </summary>
    /// <param name="msiDeviceType">The type reported by the SDK.</param>
    /// <returns>The kind, <c>null</c> if the type is not supported.</returns>
    internal static DeviceKind? GetKind(string msiDeviceType)
        => msiDeviceType switch
        {
            //Hex3l: MSI_MB provide access to the motherboard "leds" where a led must be intended as a led header (JRGB, JRAINBOW etc..) (Tested on MSI X570 Unify)
            "MSI_MB" => new DeviceKind(RGBDeviceType.Mainboard, "Motherboard", LedId.Mainboard1, new Size(40, 8)),

            //Hex3l: Every led under MSI_VGA should be a different graphics card. Handling all the cards together seems a good way to avoid overlapping of leds
            "MSI_VGA" => new DeviceKind(RGBDeviceType.GraphicsCard, "GraphicsCard", LedId.GraphicsCard1, new Size(10, 10)),

            //Hex3l: Every led under MSI_MOUSE should be a different mouse. Handling all the mouses together seems a good way to avoid overlapping of leds
            "MSI_MOUSE" => new DeviceKind(RGBDeviceType.Mouse, "Mouse", LedId.Mouse1, new Size(10, 10)),

            _ => null
        };

    /// <summary>
    /// Gets the SDK index of the specified LED.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <param name="index">Contains the index if the LED belongs to the device.</param>
    /// <returns><c>true</c> if the LED belongs to the device; otherwise, <c>false</c>.</returns>
    internal bool TryGetIndex(LedId id, out int index)
    {
        index = id - FirstLed;
        return (index >= 0) && (index < LedCount);
    }

    #endregion

    #region Types

    /// <summary>
    /// Represents a kind of device the SDK reports.
    /// </summary>
    /// <param name="DeviceType">The type of the device.</param>
    /// <param name="Model">The model of the device.</param>
    /// <param name="FirstLed">The id of the first LED.</param>
    /// <param name="LedSize">The size of a single LED.</param>
    internal sealed record DeviceKind(RGBDeviceType DeviceType, string Model, LedId FirstLed, Size LedSize);

    #endregion
}
