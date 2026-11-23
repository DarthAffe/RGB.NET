// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Core;

/// <summary>
/// Offers extensions for <see cref="Color"/> to work in the Hcl color space.
/// </summary>
public static class HclColorExtensions
{
    /// <param name="color">The color.</param>
    extension(Color color)
    {
        #region Properties & Fields

        /// <summary>
        /// Gets the h, c and l component values (Hcl color space, based on CIELAB) of this <see cref="Color"/>.
        /// h (hue) as degree in the range [0..360].
        /// c (chroma) from 0 to about 134.
        /// l (luminance) in the range [0..100].
        /// </summary>
        public (float h, float c, float l) Hcl => CalculateHclFromRgb(color.R, color.G, color.B);

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified Hcl values. Components that are <c>null</c> are kept.
        /// </summary>
        /// <param name="h">The new h value.</param>
        /// <param name="c">The new c value.</param>
        /// <param name="l">The new l value.</param>
        /// <returns>The new color.</returns>
        public Color WithHcl(float? h = null, float? c = null, float? l = null)
        {
            (float cH, float cC, float cL) = color.Hcl;
            return Color.FromHcl(h ?? cH, c ?? cC, l ?? cL, color.A);
        }

        /// <summary>
        /// Adds the specified Hcl values to this color.
        /// </summary>
        /// <param name="h">The h value to add.</param>
        /// <param name="c">The c value to add.</param>
        /// <param name="l">The l value to add.</param>
        /// <returns>The new color after the modification.</returns>
        public Color AddHcl(float h = 0, float c = 0, float l = 0)
        {
            (float cH, float cC, float cL) = color.Hcl;
            return Color.FromHcl(cH + h, cC + c, cL + l, color.A);
        }

        /// <summary>
        /// Multiplies the Hcl values of this color with the specified values.
        /// </summary>
        /// <param name="h">The value to multiply h with.</param>
        /// <param name="c">The value to multiply c with.</param>
        /// <param name="l">The value to multiply l with.</param>
        /// <returns>The new color after the modification.</returns>
        public Color MultiplyHcl(float h = 1, float c = 1, float l = 1)
        {
            (float cH, float cC, float cL) = color.Hcl;
            return Color.FromHcl(cH * h, cC * c, cL * l, color.A);
        }

        #endregion
    }

    extension(Color)
    {
        #region Factory

        /// <summary>
        /// Creates a new <see cref="Color"/> from Hcl values.
        /// </summary>
        /// <param name="h">The h (hue) component value as degree.</param>
        /// <param name="c">The c (chroma) component value.</param>
        /// <param name="l">The l (luminance) component value in the range [0..100].</param>
        /// <param name="a">The alpha component value in the range [0..1].</param>
        /// <returns>The color created from the values.</returns>
        public static Color FromHcl(float h, float c, float l, float a = 1.0f)
        {
            (float r, float g, float b) = CalculateRgbFromHcl(h, c, l);
            return new Color(a, r, g, b);
        }

        #endregion
    }

    #region Helper

    private static (float h, float c, float l) CalculateHclFromRgb(float r, float g, float b)
    {
        const float RADIANS_DEGREES_CONVERSION = 180.0f / MathF.PI;

        // ReSharper disable once InconsistentNaming - b is used above
        (float l, float a, float _b) = LabColorExtensions.CalculateLabFromRgb(r, g, b);

        float h, c;
        if (r.EqualsInTolerance(g) && r.EqualsInTolerance(b)) //DarthAffe 26.02.2021: The cumulated rounding errors are big enough to cause problems in that case
        {
            h = 0;
            c = 0;
        }
        else
        {
            h = MathF.Atan2(_b, a);
            if (h >= 0) h *= RADIANS_DEGREES_CONVERSION;
            else h = 360 - (-h * RADIANS_DEGREES_CONVERSION);

            c = MathF.Sqrt((a * a) + (_b * _b));
        }

        return (h, c, l);
    }

    private static (float r, float g, float b) CalculateRgbFromHcl(float h, float c, float l)
    {
        const float DEGREES_RADIANS_CONVERSION = MathF.PI / 180.0f;

        h *= DEGREES_RADIANS_CONVERSION;
        float a = c * MathF.Cos(h);
        float b = c * MathF.Sin(h);

        return LabColorExtensions.CalculateRgbFromLab(l, a, b);
    }

    #endregion
}
