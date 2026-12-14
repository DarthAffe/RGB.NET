// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Runtime.Intrinsics;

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

    // Lane 0 is alpha and stays 0
    private static readonly Vector128<float> WHITE = Vector128.Create(0, WHITE_X, WHITE_Y, WHITE_Z);
    private static readonly Vector128<float> INVERSE_WHITE = Vector128.Create(0, 1.0f / WHITE_X, 1.0f / WHITE_Y, 1.0f / WHITE_Z);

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
        public (float l, float a, float b) Lab
        {
            get
            {
                Vector128<float> lab = LabFromRgb(color.AsVector128());
                return (lab.GetElement(1), lab.GetElement(2), lab.GetElement(3));
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified Lab values.
        /// </summary>
        /// <remarks>
        /// Components that are <c>null</c> are kept.
        /// </remarks>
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
            => Color.FromVector128(RgbFromLab(Vector128.Create(0, l, a, b)).WithElement(0, alpha));

        #endregion
    }

    #region Helper

    // The components are in lanes 1 to 3, lane 0 is ignored and returned as 0
    internal static Vector128<float> LabFromRgb(Vector128<float> argb) => LabFromXyz(XyzColorExtensions.XyzFromRgb(argb));

    internal static Vector128<float> RgbFromLab(Vector128<float> lab) => XyzColorExtensions.RgbFromXyz(XyzFromLab(lab));

    private static Vector128<float> LabFromXyz(Vector128<float> xyz)
    {
        Vector128<float> t = xyz * INVERSE_WHITE;
        Vector128<float> f = Vector128.ConditionalSelect(Vector128.GreaterThan(t, Vector128.Create(EPSILON)),
                                                         XyzColorExtensions.Pow(t, 1.0f / 3.0f),
                                                         ((t * KAPPA) + Vector128.Create(16.0f)) * (1.0f / 116.0f));

        // l = 116 * fy - 16, a = 500 * (fx - fy), b = 200 * (fy - fz)
        Vector128<float> minuend = Vector128.Shuffle(f, Vector128.Create(0, 2, 1, 2));
        Vector128<float> subtrahend = Vector128.Shuffle(f, Vector128.Create(0, 2, 2, 3)) * Vector128.Create(0, 0, 1.0f, 1.0f);
        return ((minuend - subtrahend) * Vector128.Create(0, 116.0f, 500.0f, 200.0f)) - Vector128.Create(0, 16.0f, 0, 0);
    }

    private static Vector128<float> XyzFromLab(Vector128<float> lab)
    {
        // fy = (l + 16) / 116, fx = fy + (a / 500), fz = fy - (b / 200)
        Vector128<float> scaled = (lab + Vector128.Create(0, 16.0f, 0, 0)) * Vector128.Create(0, 1.0f / 116.0f, 1.0f / 500.0f, -1.0f / 200.0f);
        Vector128<float> fy = XyzColorExtensions.Broadcast(scaled, 1);
        Vector128<float> f = Vector128.Shuffle(scaled + (fy * Vector128.Create(0, 0, 1.0f, 1.0f)), Vector128.Create(0, 2, 1, 3));

        Vector128<float> cube = f * f * f;
        Vector128<float> t = Vector128.ConditionalSelect(Vector128.GreaterThan(cube, Vector128.Create(EPSILON)),
                                                         cube,
                                                         ((f * 116.0f) - Vector128.Create(16.0f)) * (1.0f / KAPPA));
        return t * WHITE;
    }

    #endregion
}
