// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="CorsairRGBDeviceInfo" />
/// <inheritdoc cref="IKeyboardDeviceInfo" />
/// <summary>
/// Represents the device information of a Corsair keyboard.
/// </summary>
public sealed class CorsairKeyboardRGBDeviceInfo : CorsairRGBDeviceInfo, IKeyboardDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public KeyboardLayoutType Layout { get; }

    /// <summary>
    /// Gets the physical layout of the keyboard.
    /// </summary>
    public CorsairPhysicalKeyboardLayout PhysicalLayout { get; }

    /// <summary>
    /// Gets the logical layout of the keyboard as set in CUE settings.
    /// </summary>
    public CorsairLogicalKeyboardLayout CorsairLogicalLayout { get; }

    /// <inheritdoc />
    public string? LogicalLayout { get; }

    #endregion

    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Internal constructor of managed <see cref="CorsairKeyboardRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the keyboard.</param>
    /// <param name="deviceName">The unique name of the keyboard.</param>
    internal CorsairKeyboardRGBDeviceInfo(CorsairDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    {
        this.PhysicalLayout = (CorsairPhysicalKeyboardLayout)descriptor.PhysicalLayout;
        this.CorsairLogicalLayout = (CorsairLogicalKeyboardLayout)descriptor.LogicalLayout;

        this.Layout = GetLayoutType(PhysicalLayout);
        this.LogicalLayout = GetLogicalLayoutName(CorsairLogicalLayout);
    }

    #endregion

    #region Methods

    internal static KeyboardLayoutType GetLayoutType(CorsairPhysicalKeyboardLayout layout)
        => layout switch
        {
            CorsairPhysicalKeyboardLayout.US => KeyboardLayoutType.ANSI,
            CorsairPhysicalKeyboardLayout.UK => KeyboardLayoutType.ISO,
            CorsairPhysicalKeyboardLayout.BR => KeyboardLayoutType.ABNT,
            CorsairPhysicalKeyboardLayout.JP => KeyboardLayoutType.JIS,
            CorsairPhysicalKeyboardLayout.KR => KeyboardLayoutType.KS,
            _ => KeyboardLayoutType.Unknown
        };

    internal static string? GetLogicalLayoutName(CorsairLogicalKeyboardLayout layout)
        => layout switch
        {
            CorsairLogicalKeyboardLayout.US_Int => "US",
            CorsairLogicalKeyboardLayout.NA => "NA",
            CorsairLogicalKeyboardLayout.EU => "EU",
            CorsairLogicalKeyboardLayout.UK => "UK",
            CorsairLogicalKeyboardLayout.BE => "BE",
            CorsairLogicalKeyboardLayout.BR => "BR",
            CorsairLogicalKeyboardLayout.CH => "CH",
            CorsairLogicalKeyboardLayout.CN => "CN",
            CorsairLogicalKeyboardLayout.DE => "DE",
            CorsairLogicalKeyboardLayout.ES => "ES",
            CorsairLogicalKeyboardLayout.FR => "FR",
            CorsairLogicalKeyboardLayout.IT => "IT",
            CorsairLogicalKeyboardLayout.ND => "ND",
            CorsairLogicalKeyboardLayout.RU => "RU",
            CorsairLogicalKeyboardLayout.JP => "JP",
            CorsairLogicalKeyboardLayout.KR => "KR",
            CorsairLogicalKeyboardLayout.TW => "TW",
            CorsairLogicalKeyboardLayout.MEX => "MEX",
            _ => null
        };

    #endregion
}
