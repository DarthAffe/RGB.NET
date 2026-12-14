using System;
using RGB.NET.Core;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Represents a color correction multiplying each channel with a factor, e.g. to adjust the white point of a device.
/// </summary>
/// <param name="Red">The factor of the red channel.</param>
/// <param name="Green">The factor of the green channel.</param>
/// <param name="Blue">The factor of the blue channel.</param>
internal sealed record RgbGainCorrection(float Red, float Green, float Blue) : IColorCorrection
{
    #region Methods

    /// <inheritdoc />
    public void Apply(in ColorCorrectionContext context, Span<Color> colors)
    {
        // The alpha is kept, a transparent color stays transparent
        for (int i = 0; i < colors.Length; i++)
        {
            Color color = colors[i];
            colors[i] = new Color(color.A, color.R * Red, color.G * Green, color.B * Blue);
        }
    }

    #endregion
}
