// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Core;

/// <summary>
/// Offers extensions for <see cref="Color"/> to work in the Lab color space.
/// </summary>
public static class LabColorExtensions
{
    #region Constants

    private const float WHITE_X = 95.04559271f;
    private const float WHITE_Y = 100.0f;
    private const float WHITE_Z = 108.9057751f;

    private const float EPSILON = 216.0f / 24389.0f;
    private const float KAPPA = 24389.0f / 27.0f;

    #endregion

    /// <param name="color">The color.</param>
    extension(Color color)
    {
        #region Properties & Fields

        /// <summary>
        /// Gets the L, a and b component values (CIELAB color space, D65) of this <see cref="Color"/>.
        /// L in the range [0..100].
        /// a and b around [-128..128].
        /// </summary>
        public (float l, float a, float b) Lab => CalculateLabFromRgb(color.R, color.G, color.B);

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified Lab values. Components that are <c>null</c> are kept.
        /// </summary>
        /// <param name="l">The new L value.</param>
        /// <param name="a">The new a value.</param>
        /// <param name="b">The new b value.</param>
        /// <returns>The new color.</returns>
        public Color WithLab(float? l = null, float? a = null, float? b = null)
        {
            (float cL, float cA, float cB) = color.Lab;
            return Color.FromLab(l ?? cL, a ?? cA, b ?? cB, color.A);
        }

        /// <summary>
        /// Adds the specified Lab values to this color.
        /// </summary>
        /// <param name="l">The L value to add.</param>
        /// <param name="a">The a value to add.</param>
        /// <param name="b">The b value to add.</param>
        /// <returns>The new color after the modification.</returns>
        public Color AddLab(float l = 0, float a = 0, float b = 0)
        {
            (float cL, float cA, float cB) = color.Lab;
            return Color.FromLab(cL + l, cA + a, cB + b, color.A);
        }

        /// <summary>
        /// Multiplies the Lab values of this color with the specified values.
        /// </summary>
        /// <param name="l">The value to multiply L with.</param>
        /// <param name="a">The value to multiply a with.</param>
        /// <param name="b">The value to multiply b with.</param>
        /// <returns>The new color after the modification.</returns>
        public Color MultiplyLab(float l = 1, float a = 1, float b = 1)
        {
            (float cL, float cA, float cB) = color.Lab;
            return Color.FromLab(cL * l, cA * a, cB * b, color.A);
        }

        #endregion
    }

    extension(Color)
    {
        #region Factory

        /// <summary>
        /// Creates a new <see cref="Color"/> from Lab values (CIELAB, D65).
        /// </summary>
        /// <param name="l">The L component value in the range [0..100].</param>
        /// <param name="a">The a component value.</param>
        /// <param name="b">The b component value.</param>
        /// <param name="alpha">The alpha component value in the range [0..1].</param>
        /// <returns>The color created from the values.</returns>
        public static Color FromLab(float l, float a, float b, float alpha = 1.0f)
        {
            // ReSharper disable once InconsistentNaming - b is used above
            (float r, float g, float _b) = CalculateRgbFromLab(l, a, b);
            return new Color(alpha, r, g, _b);
        }

        #endregion
    }

    #region Helper

    internal static (float l, float a, float b) CalculateLabFromRgb(float r, float g, float b)
    {
        (float x, float y, float z) = XyzColorExtensions.CalculateXyzFromRgb(r, g, b);
        return CalculateLabFromXyz(x, y, z);
    }

    internal static (float r, float g, float b) CalculateRgbFromLab(float l, float a, float b)
    {
        (float x, float y, float z) = CalculateXyzFromLab(l, a, b);
        return XyzColorExtensions.CalculateRgbFromXyz(x, y, z);
    }

    private static (float l, float a, float b) CalculateLabFromXyz(float x, float y, float z)
    {
        float fx = LabF(x / WHITE_X);
        float fy = LabF(y / WHITE_Y);
        float fz = LabF(z / WHITE_Z);

        float l = (116.0f * fy) - 16.0f;
        float a = 500.0f * (fx - fy);
        float b = 200.0f * (fy - fz);

        return (l, a, b);
    }

    private static (float x, float y, float z) CalculateXyzFromLab(float l, float a, float b)
    {
        float fy = (l + 16.0f) / 116.0f;
        float fx = (a / 500.0f) + fy;
        float fz = fy - (b / 200.0f);

        return (InverseLabF(fx) * WHITE_X, InverseLabF(fy) * WHITE_Y, InverseLabF(fz) * WHITE_Z);
    }

    private static float LabF(float t) => (t > EPSILON) ? MathF.Cbrt(t) : (((KAPPA * t) + 16.0f) / 116.0f);

    private static float InverseLabF(float f)
    {
        float cube = f * f * f;
        return (cube > EPSILON) ? cube : (((116.0f * f) - 16.0f) / KAPPA);
    }

    #endregion
}
