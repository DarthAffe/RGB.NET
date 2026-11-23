using System;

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
            byte r1 = color.R8, g1 = color.G8, b1 = color.B8;
            byte r2 = other.R8, g2 = other.G8, b2 = other.B8;

            long rmean = (r1 + r2) / 2;
            long r = r1 - r2;
            long g = g1 - g2;
            long b = b1 - b2;
            return Math.Sqrt((((512 + rmean) * r * r) >> 8) + (4 * g * g) + (((767 - rmean) * b * b) >> 8));
        }

        #endregion
    }
}
