// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer mouse.
/// </summary>
public sealed class RazerMouseRGBDevice : RazerRGBDevice
{
    #region Constructors

    internal RazerMouseRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue, new LedGrid(_Defines.MOUSE_MAX_ROW, _Defines.MOUSE_MAX_COLUMN, 10))
    { }

    #endregion
}
