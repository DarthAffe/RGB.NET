using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Asus.Native;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc />
/// <summary>
/// Represents the description of an Asus-device.
/// </summary>
/// <remarks>
/// The SDK reports no serial or other id, so the hardware key is the name of the device and its position among the devices with this name.
/// </remarks>
public sealed record AsusDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private static readonly string[] GENERIC_KEYBOARD_NAMES = ["NotebookKeyboard"];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the type of the device as reported by the SDK.
    /// </summary>
    public AsusDeviceType AsusDeviceType { get; }

    /// <summary>
    /// Gets the LEDs of the device in the order they are placed.
    /// </summary>
    internal ImmutableArray<(LedId id, AsusLedKey key)> Leds { get; }

    /// <summary>
    /// Gets the mapping of the LEDs to the keys the SDK uses.
    /// </summary>
    internal LedMapping<AsusLedKey> LedMapping { get; }

    /// <summary>
    /// Gets the size of a single LED.
    /// </summary>
    internal Size LedSize { get; }

    /// <summary>
    /// Gets the SDK-device the colors are written to, <c>null</c> if it was not read from the SDK.
    /// </summary>
    internal IAuraSyncDevice? Device { get; }

    /// <summary>
    /// Gets the collection the SDK-device is from, <c>null</c> if it was not read from the SDK.
    /// </summary>
    /// <remarks>
    /// Only referenced to keep it alive as long as the device is used.
    /// </remarks>
    internal IAuraSyncDeviceCollection? Devices { get; } //HACK DarthAffe 05.04.2021: Due to some researches this might fix the access violation in the asus-sdk

    #endregion

    #region Constructors

    internal AsusDeviceDescriptor(string provider, string hardwareKey, AsusSdkDevice device, IEnumerable<AsusKeyboardExtraMapping> extraMappings)
        : base(new DeviceId(provider, hardwareKey), GetDeviceType(device.Type).deviceType, "Asus", GetModel(device))
    {
        this.AsusDeviceType = device.Type;
        this.Device = device.Device;
        this.Devices = device.Devices;
        this.LedSize = GetLedSize(DeviceType);
        this.Leds = GetLeds(device, Model, extraMappings);

        LedMapping<AsusLedKey> mapping = new();
        foreach ((LedId id, AsusLedKey key) in Leds)
            mapping.Add(id, key);
        this.LedMapping = mapping.Freeze();

        LedSignature = LedSetSignature.From([.. Leds.Select(x => x.id)]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Describes the specified SDK-devices.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="devices">The devices as reported by the SDK, in the order of the SDK.</param>
    /// <param name="extraMappings">The extra LED mappings of keyboards.</param>
    /// <returns>The descriptions.</returns>
    internal static IEnumerable<AsusDeviceDescriptor> Describe(string provider, IEnumerable<AsusSdkDevice> devices, IReadOnlyList<AsusKeyboardExtraMapping> extraMappings)
    {
        // Devices with the same name are told apart by their order
        Dictionary<string, int> ordinals = new(StringComparer.Ordinal);
        foreach (AsusSdkDevice device in devices)
        {
            string name = DeviceId.RemoveControlCharacters(device.Name);
            int ordinal = ordinals.GetValueOrDefault(name);
            ordinals[name] = ordinal + 1;

            yield return new AsusDeviceDescriptor(provider, $"model:{name}/{ordinal}", device, extraMappings);
        }
    }

    /// <summary>
    /// Gets the device type and the id of the first LED of the specified SDK device type.
    /// </summary>
    /// <param name="type">The type reported by the SDK.</param>
    /// <returns>The device type and the first LED. Unknown types are <see cref="RGBDeviceType.Unknown"/>.</returns>
    internal static (RGBDeviceType deviceType, LedId firstLed) GetDeviceType(AsusDeviceType type)
        => type switch
        {
            AsusDeviceType.MB_RGB => (RGBDeviceType.Mainboard, LedId.Mainboard1),
            AsusDeviceType.MB_ADDRESABLE => (RGBDeviceType.LedStripe, LedId.LedStripe1),
            AsusDeviceType.VGA_RGB => (RGBDeviceType.GraphicsCard, LedId.GraphicsCard1),
            AsusDeviceType.HEADSET_RGB => (RGBDeviceType.Headset, LedId.Headset1),
            AsusDeviceType.DRAM_RGB => (RGBDeviceType.DRAM, LedId.DRAM1),
            AsusDeviceType.KEYBOARD_RGB => (RGBDeviceType.Keyboard, LedId.Keyboard_Custom1),
            AsusDeviceType.KEYBOARD_5ZONE_RGB => (RGBDeviceType.Keyboard, LedId.Keyboard_Custom1),
            AsusDeviceType.NB_KB_RGB => (RGBDeviceType.Keyboard, LedId.Keyboard_Custom1),
            AsusDeviceType.NB_KB_4ZONE_RGB => (RGBDeviceType.Keyboard, LedId.Keyboard_Custom1),
            AsusDeviceType.MOUSE_RGB => (RGBDeviceType.Mouse, LedId.Mouse1),
            AsusDeviceType.TERMINAL_RGB => (RGBDeviceType.LedController, LedId.Custom1),
            AsusDeviceType.CHASSIS_RGB => (RGBDeviceType.Chassis, LedId.Chassis1),
            _ => (RGBDeviceType.Unknown, LedId.Unknown1)
        };

    /// <summary>
    /// Gets the model of the specified SDK-device.
    /// </summary>
    /// <remarks>
    /// The SDK reports useless names for mainboards and notebook keyboards.
    /// </remarks>
    /// <param name="device">The device.</param>
    /// <returns>The model.</returns>
    internal static string GetModel(AsusSdkDevice device)
        => device.Type switch
        {
            AsusDeviceType.MB_RGB => "Motherboard",
            _ when (GetDeviceType(device.Type).deviceType == RGBDeviceType.Keyboard) && GENERIC_KEYBOARD_NAMES.Contains(device.Name) => "Keyboard",
            _ => device.Name
        };

    private static Size GetLedSize(RGBDeviceType deviceType)
        => deviceType switch
        {
            RGBDeviceType.Mainboard => new Size(40, 8),
            RGBDeviceType.Headset => new Size(40, 8),
            RGBDeviceType.Keyboard => new Size(19, 19),
            _ => new Size(10, 10)
        };

    private static ImmutableArray<(LedId id, AsusLedKey key)> GetLeds(AsusSdkDevice device, string model, IEnumerable<AsusKeyboardExtraMapping> extraMappings)
    {
        if (!AsusSdkDevice.HasKeys(device.Type))
        {
            LedId firstLed = GetDeviceType(device.Type).firstLed;
            return [.. Enumerable.Range(0, Math.Max(0, device.LightCount)).Select(i => (firstLed + i, new AsusLedKey(AsusLedType.Light, i)))];
        }

        ImmutableArray<(LedId id, AsusLedKey key)>.Builder leds = ImmutableArray.CreateBuilder<(LedId id, AsusLedKey key)>();
        HashSet<LedId> ids = [];
        HashSet<ushort> codes = [];

        LedId unknownLed = LedId.Unknown1;
        foreach (ushort code in device.KeyCodes)
        {
            if (!codes.Add(code)) continue;

            LedId id = LedMappings.KeyboardMapping.TryGetValue((AsusLedId)code, out LedId mapped) ? mapped : unknownLed++;
            if (ids.Add(id))
                leds.Add((id, new AsusLedKey(AsusLedType.Key, code)));
        }

        // Notebooks have extra lights (like the ones under wide keys) that are not keys
        AsusKeyboardExtraMapping? extraMapping = extraMappings.FirstOrDefault(x => x.Regex.IsMatch(model));
        if (extraMapping != null)
            foreach ((LedId id, int lightIndex) in extraMapping.LedMapping)
                if ((lightIndex >= 0) && (lightIndex < device.LightCount) && ids.Add(id))
                    leds.Add((id, new AsusLedKey(AsusLedType.Light, lightIndex)));

        return leds.DrainToImmutable();
    }

    #endregion
}
