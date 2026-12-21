// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDeviceInfo" />
/// <inheritdoc cref="IKeyboardDeviceInfo" />
/// <summary>
/// Represents a generic information for a <see cref="RazerKeyboardRGBDevice" />.
/// </summary>
public sealed class RazerKeyboardRGBDeviceInfo : RazerRGBDeviceInfo, IKeyboardDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public KeyboardLayoutType Layout => KeyboardLayoutType.Unknown;

    /// <inheritdoc />
    public string? LogicalLayout => null;

    #endregion

    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Internal constructor of managed <see cref="RazerKeyboardRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal RazerKeyboardRGBDeviceInfo(RazerDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    { }

    #endregion
}