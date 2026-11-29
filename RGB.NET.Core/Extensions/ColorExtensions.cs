using System;
using HPPH;

namespace RGB.NET.Core;

/// <summary>
/// Offers some extensions and helper-methods for <see cref="Color"/> related things.
/// </summary>
public static class ColorExtensions
{
    /// <param name="color">The color.</param>
    extension(Color color)
    {
        #region Methods

        /// <summary>
        /// Calculates the distance between this color and the specified color using the redmean algorithm.
        /// For more infos check https://www.compuphase.com/cmetric.htm
        /// </summary>
        /// <param name="other">The color to calculate the distance to.</param>
        /// <returns>The redmean distance between the two colors.</returns>
        public double DistanceTo(Color other)
        {
            ColorBGRA color1 = color.ToColorBGRA();
            ColorBGRA color2 = other.ToColorBGRA();

            long rmean = (color1.R + color2.R) / 2;
            long r = color1.R - color2.R;
            long g = color1.G - color2.G;
            long b = color1.B - color2.B;
            return Math.Sqrt((((512 + rmean) * r * r) >> 8) + (4 * g * g) + (((767 - rmean) * b * b) >> 8));
        }

        #endregion
    }
}
