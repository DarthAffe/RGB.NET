using RGB.NET.Core;

namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc cref="CoolerMasterRGBDeviceInfo" />
/// <inheritdoc cref="IKeyboardDeviceInfo" />
/// <summary>
/// Represents the device information of a CoolerMaster keyboard.
/// </summary>
public sealed class CoolerMasterKeyboardRGBDeviceInfo : CoolerMasterRGBDeviceInfo, IKeyboardDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public KeyboardLayoutType Layout { get; }

    /// <summary>
    /// Gets the <see cref="CoolerMasterPhysicalKeyboardLayout"/> of the keyboard.
    /// </summary>
    public CoolerMasterPhysicalKeyboardLayout PhysicalLayout { get; }

    /// <inheritdoc />
    public string? LogicalLayout => null;

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="CoolerMasterKeyboardRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the keyboard.</param>
    /// <param name="deviceName">The unique name of the keyboard.</param>
    internal CoolerMasterKeyboardRGBDeviceInfo(CoolerMasterDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    {
        this.PhysicalLayout = descriptor.PhysicalLayout;
        this.Layout = GetLayoutType(PhysicalLayout);
    }

    #endregion

    #region Methods

    internal static KeyboardLayoutType GetLayoutType(CoolerMasterPhysicalKeyboardLayout layout)
        => layout switch
        {
            CoolerMasterPhysicalKeyboardLayout.US => KeyboardLayoutType.ANSI,
            CoolerMasterPhysicalKeyboardLayout.EU => KeyboardLayoutType.ISO,
            CoolerMasterPhysicalKeyboardLayout.JP => KeyboardLayoutType.JIS,
            _ => KeyboardLayoutType.Unknown
        };

    #endregion
}
