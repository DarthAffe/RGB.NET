using HidSharp;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc />
/// <summary>
/// Represents the description of a PlayStation controller.
/// </summary>
/// <remarks>
/// The controllers report no serial number that can be read reliably. The hardware key is the device path, like "path:\\?\hid#vid_054c&amp;pid_0ce6…",
/// so a controller keeps it as long as it is plugged into the same USB port or stays paired. Connected by USB and bluetooth it is two devices.
/// </remarks>
public sealed record PlayStationDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the type of the controller.
    /// </summary>
    public PlayStationControllerType ControllerType { get; }

    /// <summary>
    /// Gets the connection of the controller.
    /// </summary>
    public PlayStationTransport Transport { get; }

    /// <summary>
    /// Gets the HID-interface of the controller.
    /// </summary>
    internal HidDevice HidDevice { get; }

    #endregion

    #region Constructors

    internal PlayStationDeviceDescriptor(string provider, HidDeviceDefinition<PlayStationControllerType> definition, HidDevice device, PlayStationTransport transport)
        : base(new DeviceId(provider, $"path:{device.DevicePath}"), definition.DeviceType, "Sony", definition.Model)
    {
        this.ControllerType = definition.ProviderData;
        this.Transport = transport;
        this.HidDevice = device;
        UsbId = definition.UsbId;

        LedSignature = LedSetSignature.From(LedMappings.Get(ControllerType));
    }

    #endregion
}
