using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the device and LEDs a <see cref="IColorCorrection"/> is applied to.
/// </summary>
/// <remarks>
/// It points to the LEDs of the current configuration, so it can only be used during the call.
/// </remarks>
public readonly ref struct ColorCorrectionContext
{
    #region Properties & Fields

    /// <summary>
    /// Gets the device the colors belong to.
    /// </summary>
    public IRGBDevice Device { get; }

    /// <summary>
    /// Gets the LEDs in slot order, one per color.
    /// </summary>
    public ReadOnlySpan<Led> Leds { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ColorCorrectionContext"/> struct.
    /// </summary>
    /// <param name="device">The device the colors belong to.</param>
    /// <param name="leds">The LEDs in slot order, one per color.</param>
    public ColorCorrectionContext(IRGBDevice device, ReadOnlySpan<Led> leds)
    {
        ArgumentNullException.ThrowIfNull(device);

        this.Device = device;
        this.Leds = leds;
    }

    #endregion
}
