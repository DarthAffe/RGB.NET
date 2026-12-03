// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Collections.Immutable;
using System.Xml.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Represents the layout of a <see cref="IRGBDevice"/>.
/// </summary>
public sealed class DeviceLayout
{
    #region Constants

    internal const float DEFAULT_LED_UNIT_SIZE = 19.0f;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the name of the <see cref="DeviceLayout"/>.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the description of the <see cref="DeviceLayout"/>.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the author of the <see cref="DeviceLayout"/>.
    /// </summary>
    public string? Author { get; init; }

    /// <summary>
    /// Gets the vendor of the device.
    /// </summary>
    public string? Vendor { get; init; }

    /// <summary>
    /// Gets the model of the device.
    /// </summary>
    public string? Model { get; init; }

    /// <summary>
    /// Gets the <see cref="RGBDeviceType"/> of the device.
    /// </summary>
    public RGBDeviceType Type { get; init; }

    /// <summary>
    /// Gets the <see cref="Core.Shape"/> of the device.
    /// </summary>
    public Shape Shape { get; init; } = Shape.Rectangle;

    /// <summary>
    /// Gets the width of the device in mm.
    /// </summary>
    public float Width { get; init; }

    /// <summary>
    /// Gets the height of the device in mm.
    /// </summary>
    public float Height { get; init; }

    /// <summary>
    /// Gets the width of one 'unit' in mm, used for LED sizes that are not given in mm.
    /// </summary>
    public float LedUnitWidth { get; init; } = DEFAULT_LED_UNIT_SIZE;

    /// <summary>
    /// Gets the height of one 'unit' in mm, used for LED sizes that are not given in mm.
    /// </summary>
    public float LedUnitHeight { get; init; } = DEFAULT_LED_UNIT_SIZE;

    /// <summary>
    /// Gets the layouts of the LEDs in the order they are defined.
    /// </summary>
    public ImmutableArray<LedLayout> Leds
    {
        get;
        init => field = value.IsDefault ? [] : value;
    } = [];

    /// <summary>
    /// Gets the 'CustomData' element of the layout.
    /// </summary>
    /// <remarks>
    /// It is up to the app to parse it.
    /// It is always saved as 'CustomData', whatever the name of the element is.
    /// </remarks>
    public XElement? CustomData { get; init; }

    #endregion
}
