// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Runtime.Intrinsics;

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
        public Color WithRed(float r) => Color.FromVector128Unclamped(color.AsVector128().WithElement(1, r.Clamp(0, 1)));

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified green value.
        /// </summary>
        /// <param name="g">The new green component value in the range [0..1].</param>
        /// <returns>The new color.</returns>
        public Color WithGreen(float g) => Color.FromVector128Unclamped(color.AsVector128().WithElement(2, g.Clamp(0, 1)));

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified blue value.
        /// </summary>
        /// <param name="b">The new blue component value in the range [0..1].</param>
        /// <returns>The new color.</returns>
        public Color WithBlue(float b) => Color.FromVector128Unclamped(color.AsVector128().WithElement(3, b.Clamp(0, 1)));

        /// <summary>
        /// Adds the specified RGB-percent values to this color.
        /// </summary>
        /// <remarks>
        /// The results are clamped to [0..1].
        /// </remarks>
        /// <param name="r">The red value to add.</param>
        /// <param name="g">The green value to add.</param>
        /// <param name="b">The blue value to add.</param>
        /// <returns>The new color after the modification.</returns>
        public Color AddRgb(float r = 0, float g = 0, float b = 0) => Color.FromVector128(color.AsVector128() + Vector128.Create(0, r, g, b));

        /// <summary>
        /// Multiplies the RGB values of this color with the specified values.
        /// </summary>
        /// <remarks>
        /// The results are clamped to [0..1].
        /// </remarks>
        /// <param name="r">The value to multiply red with.</param>
        /// <param name="g">The value to multiply green with.</param>
        /// <param name="b">The value to multiply blue with.</param>
        /// <returns>The new color after the modification.</returns>
        public Color MultiplyRgb(float r = 1, float g = 1, float b = 1) => Color.FromVector128(color.AsVector128() * Vector128.Create(1, r, g, b));

        #endregion
    }
}
