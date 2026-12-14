using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Layout;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc />
/// <summary>
/// Represents the description of a simulated device.
/// </summary>
/// <remarks>
/// The hardware key is the one passed to <see cref="DebugDeviceProvider.SimulateArrive"/>.
/// </remarks>
public sealed record DebugDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the layout the device is built from.
    /// </summary>
    public DeviceLayout Layout { get; }

    #endregion

    #region Constructors

    internal DebugDeviceDescriptor(DeviceId id, DeviceLayout layout)
        : base(id, layout.Type == RGBDeviceType.None ? RGBDeviceType.Unknown : layout.Type, layout.Vendor ?? "RGB.NET", layout.Model ?? "Debug")
    {
        this.Layout = layout;

        LedSignature = GetLedSignature(layout);
    }

    #endregion

    #region Methods

    private static LedSetSignature GetLedSignature(DeviceLayout layout)
    {
        HashSet<LedId> ids = [];
        foreach (LedLayout led in layout.Leds)
            if (led.LedId is LedId id)
                ids.Add(id);

        return LedSetSignature.From([.. ids]);
    }

    #endregion
}
