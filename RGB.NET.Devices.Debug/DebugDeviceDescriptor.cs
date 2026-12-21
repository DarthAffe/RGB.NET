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
/// The hardware key is the one passed to <see cref="DebugDeviceProvider.SimulateArrive(DeviceLayout, string)"/>.
/// </remarks>
public sealed record DebugDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the layout the device is built from.
    /// </summary>
    public DeviceLayout Layout { get; }

    /// <summary>
    /// Gets the physical layout of a simulated keyboard.
    /// </summary>
    public KeyboardLayoutType KeyboardLayout { get; }

    /// <summary>
    /// Gets the logical layout of a simulated keyboard.
    /// </summary>
    public string? LogicalLayout { get; }

    internal bool IsKeyboard => DeviceType == RGBDeviceType.Keyboard;

    #endregion

    #region Constructors

    internal DebugDeviceDescriptor(DeviceId id, DeviceLayout layout, KeyboardLayoutType keyboardLayout, string? logicalLayout)
        : base(id, layout.Type == RGBDeviceType.None ? RGBDeviceType.Unknown : layout.Type, layout.Vendor ?? "RGB.NET", layout.Model ?? "Debug")
    {
        this.Layout = layout;
        this.KeyboardLayout = keyboardLayout;
        this.LogicalLayout = logicalLayout;

        // A keyboard gets the LEDs of its variant
        LedSignature = GetLedSignature(IsKeyboard ? layout.GetVariant(keyboardLayout) : layout);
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
