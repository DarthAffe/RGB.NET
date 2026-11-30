using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc cref="RGBDevice{TDeviceInfo,NovationLedKey}" />
/// <summary>
/// Represents a generic Novation-device. (launchpad).
/// </summary>
public abstract class NovationRGBDevice<TDeviceInfo> : RGBDevice<TDeviceInfo, NovationLedKey>, INovationRGBDevice
    where TDeviceInfo : NovationRGBDeviceInfo
{
    #region Properties & Fields

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    internal MidiUpdateQueue DeviceQueue => (MidiUpdateQueue)Queue;

    #endregion

    #region Constructors

    private protected NovationRGBDevice(NovationDeviceDescriptor descriptor, TDeviceInfo info, MidiUpdateQueue queue)
        : base(descriptor.Id, info, queue)
    { }

    #endregion
}
