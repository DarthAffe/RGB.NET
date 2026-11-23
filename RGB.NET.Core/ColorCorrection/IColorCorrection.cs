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
    /// </remarks>
    /// <param name="colors">The colors to correct.</param>
    void Apply(Span<Color> colors);
}
