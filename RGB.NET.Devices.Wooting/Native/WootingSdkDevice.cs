using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Wooting.Native;

/// <summary>
/// Represents a device as reported by the native SDK.
/// </summary>
/// <param name="Index">The index of the device in the SDK.</param>
/// <param name="Model">The model of the device, like "Wooting Two HE".</param>
/// <param name="DeviceType">The type of the device.</param>
/// <param name="Layout">The physical layout of the device.</param>
/// <param name="V2Interface">A bool indicating whether the device uses the v2 interface, which moves the data of feature responses by one byte.</param>
internal sealed record WootingSdkDevice(byte Index, string Model, WootingDeviceType DeviceType, WootingLayoutType Layout, bool V2Interface)
{
    #region Methods

    /// <summary>
    /// Creates the device from the specified native structure.
    /// </summary>
    /// <param name="index">The index of the device.</param>
    /// <param name="info">The device info returned by the SDK.</param>
    /// <returns>The device or <c>null</c> if it has no RGB, like the UwU without RGB.</returns>
    internal static unsafe WootingSdkDevice? From(byte index, _WootingDeviceInfo* info)
    {
        if ((info == null) || (info->connected == 0) || (info->ledIndexMax == 0)) return null;

        string model = info->model == null ? string.Empty : Marshal.PtrToStringUTF8((nint)info->model) ?? string.Empty;
        return new WootingSdkDevice(index, model, info->deviceType, info->layout, info->v2Interface != 0);
    }

    #endregion
}
