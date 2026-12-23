using System.Collections.Immutable;
using RGB.NET.Devices.Asus.Native;

namespace RGB.NET.Devices.Asus;

/// <summary>
/// Represents a device as the ASUS-SDK reports it.
/// </summary>
/// <param name="Name">The name as reported by the SDK.</param>
/// <param name="Type">The type of the device.</param>
/// <param name="LightCount">The number of lights of the device.</param>
/// <param name="KeyCodes">The codes of the keys of keyboards in the order of the SDK. It is empty for all other devices.</param>
internal sealed record AsusSdkDevice(string Name, AsusDeviceType Type, int LightCount, ImmutableArray<ushort> KeyCodes)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the SDK-device the colors are written to, <c>null</c> if it was not read from the SDK.
    /// </summary>
    public IAuraSyncDevice? Device { get; init; }

    /// <summary>
    /// Gets the collection the SDK-device is from, <c>null</c> if it was not read from the SDK.
    /// </summary>
    public IAuraSyncDeviceCollection? Devices { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the device at the specified index from the SDK.
    /// </summary>
    /// <param name="devices">The devices of the SDK.</param>
    /// <param name="index">The index of the device.</param>
    /// <returns>The device.</returns>
    internal static AsusSdkDevice Read(IAuraSyncDeviceCollection devices, int index)
    {
        IAuraSyncDevice device = devices.get_Item(index);
        AsusDeviceType type = (AsusDeviceType)device.get_Type();

        ImmutableArray<ushort> keyCodes = [];
        if (HasKeys(type) && (device is IAuraSyncKeyboard keyboard))
        {
            IAuraRgbKeyCollection keys = keyboard.get_Keys();
            int count = keys.get_Count();

            ImmutableArray<ushort>.Builder codes = ImmutableArray.CreateBuilder<ushort>(count);
            for (int i = 0; i < count; i++)
                codes.Add(keys.get_Item(i).get_Code());

            keyCodes = codes.MoveToImmutable();
        }

        return new AsusSdkDevice(device.get_Name() ?? string.Empty, type, device.get_Lights().get_Count(), keyCodes) { Device = device, Devices = devices };
    }

    /// <summary>
    /// Gets a bool indicating whether devices of the specified type address their LEDs by key codes instead of their lights.
    /// </summary>
    /// <param name="type">The type reported by the SDK.</param>
    /// <returns><c>true</c> if the LEDs are keys; otherwise, <c>false</c>.</returns>
    internal static bool HasKeys(AsusDeviceType type) => type is AsusDeviceType.KEYBOARD_RGB or AsusDeviceType.NB_KB_RGB;

    #endregion
}
