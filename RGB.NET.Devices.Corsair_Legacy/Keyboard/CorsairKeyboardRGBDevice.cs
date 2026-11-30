// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair keyboard.
/// </summary>
public sealed class CorsairKeyboardRGBDevice : CorsairRGBDevice, IKeyboard
{
    #region Properties & Fields

    IKeyboardDeviceInfo IKeyboard.DeviceInfo => (IKeyboardDeviceInfo)DeviceInfo;

    #endregion

    #region Constructors

    internal CorsairKeyboardRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairKeyboardRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
