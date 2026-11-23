// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

namespace RGB.NET.Core;

/// <summary>
/// Offers extensions for <see cref="Color"/> to work in the RGB color space.
/// </summary>
public static class RgbColorExtensions
{
    /// <param name="color">The color.</param>
    extension(Color color)
    {
        #region Properties & Fields

        /// <summary>
        /// Gets the alpha component value of this <see cref="Color"/> as byte in the range [0..255].
        /// </summary>
        public byte A8 => color.A.GetByteValueFromPercentage();

        /// <summary>
        /// Gets the red component value of this <see cref="Color"/> as byte in the range [0..255].
        /// </summary>
        public byte R8 => color.R.GetByteValueFromPercentage();

        /// <summary>
        /// Gets the green component value of this <see cref="Color"/> as byte in the range [0..255].
        /// </summary>
        public byte G8 => color.G.GetByteValueFromPercentage();

        /// <summary>
        /// Gets the blue component value of this <see cref="Color"/> as byte in the range [0..255].
        /// </summary>
        public byte B8 => color.B.GetByteValueFromPercentage();

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified red value.
        /// </summary>
        /// <param name="r">The new red component value in the range [0..1].</param>
        /// <returns>The new color.</returns>
        public Color WithRed(float r) => new(color.A, r, color.G, color.B);

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified green value.
        /// </summary>
        /// <param name="g">The new green component value in the range [0..1].</param>
        /// <returns>The new color.</returns>
        public Color WithGreen(float g) => new(color.A, color.R, g, color.B);

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified blue value.
        /// </summary>
        /// <param name="b">The new blue component value in the range [0..1].</param>
        /// <returns>The new color.</returns>
        public Color WithBlue(float b) => new(color.A, color.R, color.G, b);

        /// <summary>
        /// Adds the specified RGB-percent values to this color. The results are clamped to [0..1].
        /// </summary>
        /// <param name="r">The red value to add.</param>
        /// <param name="g">The green value to add.</param>
        /// <param name="b">The blue value to add.</param>
        /// <returns>The new color after the modification.</returns>
        public Color AddRgb(float r = 0, float g = 0, float b = 0) => new(color.A, color.R + r, color.G + g, color.B + b);

        /// <summary>
        /// Multiplies the RGB values of this color with the specified values. The results are clamped to [0..1].
        /// </summary>
        /// <param name="r">The value to multiply red with.</param>
        /// <param name="g">The value to multiply green with.</param>
        /// <param name="b">The value to multiply blue with.</param>
        /// <returns>The new color after the modification.</returns>
        public Color MultiplyRgb(float r = 1, float g = 1, float b = 1) => new(color.A, color.R * r, color.G * g, color.B * b);

        #endregion
    }
}
