// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents a generic color-correction.
/// </summary>
public interface IColorCorrection
{
    /// <summary>
    /// Applies the <see cref="IColorCorrection"/> to the specified colors.
    /// </summary>
    /// <remarks>
    /// Called once per device and update with the colors of all LEDs, in the order of the LEDs.
    /// The colors are opaque, translucent ones are composited before as set by <see cref="SurfaceOptions.CompositeOverBlack"/>.
    /// Over transparent, a LED that is not driven has a transparent color. Keep its alpha at 0 to leave the LED to the device.
    /// </remarks>
    /// <param name="context">The device and its LEDs, one per color.</param>
    /// <param name="colors">The colors to correct.</param>
    void Apply(in ColorCorrectionContext context, Span<Color> colors);
}
