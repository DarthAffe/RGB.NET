using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Corsair-device.
/// </summary>
/// <remarks>
/// The hardware key is the serial number of the iCUE device, or its SDK id if it has none or one with control characters.
/// Devices connected to a channel, like the fans of a controller, are separate devices with the key "{controller key}/ch{channel}/{index}".
/// </remarks>
public sealed partial record CorsairDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the id the iCUE-SDK uses for the device.
    /// </summary>
    /// <remarks>
    /// Devices connected to a channel share it with their controller.
    /// </remarks>
    public string SdkDeviceId { get; }

    /// <summary>
    /// Gets the type of the iCUE device.
    /// </summary>
    /// <remarks>
    /// Devices connected to a channel have the type of their controller.
    /// </remarks>
    public CorsairDeviceType CorsairDeviceType { get; }

    /// <summary>
    /// Gets the type of the device connected to a channel, <c>null</c> if it is not connected to one.
    /// </summary>
    public CorsairChannelDeviceType? ChannelDeviceType { get; }

    /// <summary>
    /// Gets the physical layout of keyboards.
    /// </summary>
    public CorsairPhysicalKeyboardLayout PhysicalLayout { get; }

    /// <summary>
    /// Gets the logical layout of keyboards as set in iCUE.
    /// </summary>
    public CorsairLogicalKeyboardLayout LogicalLayout { get; }

    /// <summary>
    /// Gets the index of the first LED of this device in the LEDs of the iCUE device.
    /// </summary>
    public int LedOffset { get; }

    /// <summary>
    /// Gets the LEDs of the device in the order of the SDK.
    /// </summary>
    internal ImmutableArray<CorsairLedPosition> Leds { get; }

    /// <summary>
    /// Gets the mapping of the LEDs to the ids the SDK uses.
    /// </summary>
    internal LedMapping<CorsairLedId> LedMapping { get; }

    #endregion

    #region Constructors

    internal CorsairDeviceDescriptor(string provider, string hardwareKey, CorsairSdkDevice device, RGBDeviceType deviceType, string model,
                                     CorsairChannelDeviceType? channelDeviceType, int ledOffset, ImmutableArray<CorsairLedPosition> leds)
        : base(new DeviceId(provider, hardwareKey), deviceType, "Corsair", model)
    {
        this.SdkDeviceId = device.Id;
        this.CorsairDeviceType = device.Type;
        this.ChannelDeviceType = channelDeviceType;
        this.PhysicalLayout = device.PhysicalLayout;
        this.LogicalLayout = device.LogicalLayout;
        this.LedOffset = ledOffset;
        this.Leds = leds;
        this.LedMapping = LedMappings.Create(deviceType, leds.Select(x => x.Id));

        LedSignature = LedSetSignature.From(LedMapping);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Describes the specified iCUE device and the devices connected to its channels.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="device">The device as reported by the SDK.</param>
    /// <returns>The descriptions. The iCUE device itself is left out if all its LEDs belong to its channels.</returns>
    internal static IEnumerable<CorsairDeviceDescriptor> Describe(string provider, CorsairSdkDevice device)
    {
        string key = GetHardwareKey(device);

        int deviceLedCount = device.LedCount - device.Channels.Sum(x => x.LedCount);
        if (deviceLedCount > 0)
            yield return new CorsairDeviceDescriptor(provider, key, device, GetDeviceType(device.Type), GetModel(device.Model), null, 0, GetLeds(device, 0, deviceLedCount));

        int channelOffset = Math.Max(0, deviceLedCount);
        for (int channel = 0; channel < device.Channels.Length; channel++)
        {
            int offset = channelOffset;
            ImmutableArray<CorsairChannelDevice> channelDevices = device.Channels[channel].Devices;
            for (int index = 0; index < channelDevices.Length; index++)
            {
                (CorsairChannelDeviceType type, int ledCount) = channelDevices[index];
                (RGBDeviceType deviceType, string model) = GetChannelDevice(device.Model, type, ledCount);

                yield return new CorsairDeviceDescriptor(provider, $"{key}/ch{channel}/{index}", device, deviceType, model, type, offset, GetLeds(device, offset, ledCount));
                offset += ledCount;
            }

            // Not every device of a channel is listed
            channelOffset += device.Channels[channel].LedCount;
        }
    }

    /// <summary>
    /// Gets the hardware key of the specified iCUE device.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <returns>The hardware key.</returns>
    internal static string GetHardwareKey(CorsairSdkDevice device)
        => DeviceId.IsValidHardwareKey(device.Serial) ? $"serial:{device.Serial}" : $"id:{DeviceId.RemoveControlCharacters(device.Id)}";

    private static ImmutableArray<CorsairLedPosition> GetLeds(CorsairSdkDevice device, int offset, int count)
    {
        int start = Math.Min(offset, device.Leds.Length);
        return device.Leds.AsSpan(start, Math.Clamp(count, 0, device.Leds.Length - start)).ToImmutableArray();
    }

    /// <summary>
    /// Gets the model of the specified iCUE device without the "DEMO" iCUE adds to demo devices.
    /// </summary>
    /// <param name="model">The model reported by the SDK.</param>
    /// <returns>The model.</returns>
    internal static string GetModel(string model) => DemoRegex().Replace(model, string.Empty);

    /// <summary>
    /// Gets the device type of the specified iCUE device type.
    /// </summary>
    /// <param name="type">The type reported by the SDK.</param>
    /// <returns>The device type. Unknown types are <see cref="RGBDeviceType.Unknown"/>.</returns>
    internal static RGBDeviceType GetDeviceType(CorsairDeviceType type)
        => type switch
        {
            CorsairDeviceType.Keyboard => RGBDeviceType.Keyboard,
            CorsairDeviceType.Mouse => RGBDeviceType.Mouse,
            CorsairDeviceType.Headset => RGBDeviceType.Headset,
            CorsairDeviceType.Mousemat => RGBDeviceType.Mousepad,
            CorsairDeviceType.HeadsetStand => RGBDeviceType.HeadsetStand,
            CorsairDeviceType.MemoryModule => RGBDeviceType.DRAM,
            CorsairDeviceType.Motherboard => RGBDeviceType.Mainboard,
            CorsairDeviceType.GraphicsCard => RGBDeviceType.GraphicsCard,
            CorsairDeviceType.Touchbar => RGBDeviceType.LedStripe,
            CorsairDeviceType.Cooler => RGBDeviceType.Cooler,
            CorsairDeviceType.GameController => RGBDeviceType.GameController,
            _ => RGBDeviceType.Unknown
        };

    /// <summary>
    /// Gets the device type and model of a device connected to a channel.
    /// </summary>
    /// <param name="controllerModel">The model of the iCUE device the channel belongs to.</param>
    /// <param name="type">The type of the connected device.</param>
    /// <param name="ledCount">The number of LEDs of the connected device.</param>
    /// <returns>The device type and model. Unknown types are <see cref="RGBDeviceType.Unknown"/>.</returns>
    internal static (RGBDeviceType deviceType, string model) GetChannelDevice(string controllerModel, CorsairChannelDeviceType type, int ledCount)
        => type switch
        {
            CorsairChannelDeviceType.FanHD => (RGBDeviceType.Fan, "HD Fan"),
            CorsairChannelDeviceType.FanSP => (RGBDeviceType.Fan, "SP Fan"),
            CorsairChannelDeviceType.FanLL => (RGBDeviceType.Fan, "LL Fan"),
            CorsairChannelDeviceType.FanML => (RGBDeviceType.Fan, "ML Fan"),
            CorsairChannelDeviceType.FanQL => (RGBDeviceType.Fan, "QL Fan"),
            CorsairChannelDeviceType.FanQX => (RGBDeviceType.Fan, "QX Fan"),
            CorsairChannelDeviceType.EightLedSeriesFan => (RGBDeviceType.Fan, controllerModel == "iCUE LINK System Hub" ? "RX Fan" : "8-Led-Series Fan"),
            CorsairChannelDeviceType.DAP => (RGBDeviceType.Fan, "DAP Fan"),
            CorsairChannelDeviceType.Pump => (RGBDeviceType.Cooler, "Pump"),
            CorsairChannelDeviceType.WaterBlock => (RGBDeviceType.Cooler, "Water Block"),
            CorsairChannelDeviceType.Strip => (RGBDeviceType.LedStripe, GetStripModel(controllerModel, ledCount)),
            CorsairChannelDeviceType.DRAM => (RGBDeviceType.DRAM, "DRAM"),

            // LX Fans are reported with an invalid type
            _ when (controllerModel == "iCUE LINK System Hub") && (ledCount == 18) => (RGBDeviceType.Fan, "LX Fan"),
            _ => (RGBDeviceType.Unknown, "Unknown Device")
        };

    private static string GetStripModel(string controllerModel, int ledCount)
    {
        if (controllerModel != "LS100 Starter Kit") return "LED Strip";

        // LS100 Led Strips are reported as one big strip if configured in monitor mode in iCUE, 138 LEDs for dual monitor, 84 for single
        // Any other value means an "External LED Strip" in iCUE, these are reported per-strip, 15 for short strips, 27 for long
        return ledCount switch
        {
            138 => "LS100 LED Strip (dual monitor)",
            84 => "LS100 LED Strip (single monitor)",
            15 => "LS100 LED Strip (short)",
            27 => "LS100 LED Strip (long)",
            _ => "LED Strip"
        };
    }

    [GeneratedRegex(" ?DEMO", RegexOptions.IgnoreCase)]
    private static partial Regex DemoRegex();

    #endregion
}
