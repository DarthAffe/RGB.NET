// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Runtime.Intrinsics;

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
        /// h (hue) as degree in the range [0..360).
        /// c (chroma) from 0 to about 134.
        /// l (luminance) in the range [0..100].
        /// </summary>
        public (float h, float c, float l) Hcl => CalculateHclFromRgb(color);

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified Hcl values.
        /// </summary>
        /// <remarks>
        /// Components that are <c>null</c> are kept.
        /// </remarks>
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
        /// <param name="alpha">The alpha component value in the range [0..1].</param>
        /// <returns>The color created from the values.</returns>
        public static Color FromHcl(float h, float c, float l, float alpha = 1.0f)
            => Color.FromVector128(CalculateRgbFromHcl(h, c, l).WithElement(0, alpha));

        #endregion
    }

    #region Helper

    private static (float h, float c, float l) CalculateHclFromRgb(Color color)
    {
        const float RADIANS_DEGREES_CONVERSION = 180.0f / MathF.PI;

        Vector128<float> lab = LabColorExtensions.LabFromRgb(color.AsVector128());
        float l = lab.GetElement(1);
        float a = lab.GetElement(2);
        float b = lab.GetElement(3);

        float h, c;
        if (color.R.EqualsInTolerance(color.G) && color.R.EqualsInTolerance(color.B)) //DarthAffe 26.02.2021: The cumulated rounding errors are big enough to cause problems in that case
        {
            h = 0;
            c = 0;
        }
        else
        {
            h = MathF.Atan2(b, a) * RADIANS_DEGREES_CONVERSION;
            if (h < 0) h += 360;

            // Tiny negative angles round to 360
            if (h >= 360) h = 0;

            c = MathF.Sqrt((a * a) + (b * b));
        }

        return (h, c, l);
    }

    // MathF.SinCos is slower than both calls
    private static Vector128<float> CalculateRgbFromHcl(float h, float c, float l)
    {
        const float DEGREES_RADIANS_CONVERSION = MathF.PI / 180.0f;

        h *= DEGREES_RADIANS_CONVERSION;
        float a = c * MathF.Cos(h);
        float b = c * MathF.Sin(h);

        return LabColorExtensions.RgbFromLab(Vector128.Create(0, l, a, b));
    }

    #endregion
}
