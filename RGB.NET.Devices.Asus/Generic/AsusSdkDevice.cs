using System.Collections.Immutable;
using AuraServiceLib;

namespace RGB.NET.Devices.Asus;

/// <summary>
/// Represents a device as the ASUS SDK reports it.
/// </summary>
/// <param name="Name">The name as reported by the SDK.</param>
/// <param name="Type">The type of the device.</param>
/// <param name="LightCount">The number of lights of the device.</param>
/// <param name="KeyCodes">The codes of the keys of keyboards in the order of the SDK. It's empty for all other devices.</param>
internal sealed record AsusSdkDevice(string Name, AsusDeviceType Type, int LightCount, ImmutableArray<ushort> KeyCodes)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the SDK-device the colors are written to, <c>null</c> if it wasn't read from the SDK.
    /// </summary>
    public IAuraSyncDevice? Device { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the specified device from the SDK.
    /// </summary>
    /// <param name="device">The SDK-device.</param>
    /// <returns>The device.</returns>
    internal static AsusSdkDevice Read(IAuraSyncDevice device)
    {
        AsusDeviceType type = (AsusDeviceType)device.Type;

        ImmutableArray<ushort> keyCodes = [];
        if (HasKeys(type) && (device is IAuraSyncKeyboard keyboard))
        {
            IAuraRgbKeyCollection keys = keyboard.Keys;
            int count = keys.Count;

            ImmutableArray<ushort>.Builder codes = ImmutableArray.CreateBuilder<ushort>(count);
            for (int i = 0; i < count; i++)
                codes.Add(keys[i].Code);

            keyCodes = codes.MoveToImmutable();
        }

        return new AsusSdkDevice(device.Name ?? string.Empty, type, device.Lights.Count, keyCodes) { Device = device };
    }

    /// <summary>
    /// Gets a value indicating whether devices of the specified type address their LEDs by key codes instead of their lights.
    /// </summary>
    /// <param name="type">The type reported by the SDK.</param>
    /// <returns><c>true</c> if the LEDs are keys; otherwise, <c>false</c>.</returns>
    internal static bool HasKeys(AsusDeviceType type) => type is AsusDeviceType.KEYBOARD_RGB or AsusDeviceType.NB_KB_RGB;

    #endregion
}
