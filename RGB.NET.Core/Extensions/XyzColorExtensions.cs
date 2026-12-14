// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace RGB.NET.Core;

/// <summary>
/// Offers extensions for <see cref="Color"/> to work in the XYZ color space.
/// </summary>
public static class XyzColorExtensions
{
    #region Constants

    // Columns of the sRGB (D65) matrices, scaled to XYZ in [0..100], lane 0 is alpha and stays 0
    private static readonly Vector128<float> TO_XYZ_R = Vector128.Create(0, 41.23907993f, 21.26390059f, 1.933081872f);
    private static readonly Vector128<float> TO_XYZ_G = Vector128.Create(0, 35.75843394f, 71.51686788f, 11.91947798f);
    private static readonly Vector128<float> TO_XYZ_B = Vector128.Create(0, 18.04807884f, 7.219231536f, 95.05321522f);

    private static readonly Vector128<float> TO_RGB_X = Vector128.Create(0, 0.03240969942f, -0.009692436363f, 0.000556300797f);
    private static readonly Vector128<float> TO_RGB_Y = Vector128.Create(0, -0.01537383178f, 0.01875967502f, -0.002039769589f);
    private static readonly Vector128<float> TO_RGB_Z = Vector128.Create(0, -0.004986107603f, 0.0004155505741f, 0.01056971514f);

    #endregion

    /// <param name="color">The color.</param>
    extension(Color color)
    {
        #region Properties & Fields

        /// <summary>
        /// Gets the X, Y and Z component values (XYZ color space, D65) of this <see cref="Color"/>.
        /// X in the range [0..95.046].
        /// Y in the range [0..100].
        /// Z in the range [0..108.906].
        /// </summary>
        public (float x, float y, float z) Xyz
        {
            get
            {
                Vector128<float> xyz = XyzFromRgb(color.AsVector128());
                return (xyz.GetElement(1), xyz.GetElement(2), xyz.GetElement(3));
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified XYZ values.
        /// </summary>
        /// <remarks>
        /// Components that are <c>null</c> are kept.
        /// </remarks>
        /// <param name="x">The new X value.</param>
        /// <param name="y">The new Y value.</param>
        /// <param name="z">The new Z value.</param>
        /// <returns>The new color.</returns>
        public Color WithXyz(float? x = null, float? y = null, float? z = null)
        {
            (float cX, float cY, float cZ) = color.Xyz;
            return Color.FromXyz(x ?? cX, y ?? cY, z ?? cZ, color.A);
        }

        /// <summary>
        /// Adds the specified XYZ values to this color.
        /// </summary>
        /// <param name="x">The X value to add.</param>
        /// <param name="y">The Y value to add.</param>
        /// <param name="z">The Z value to add.</param>
        /// <returns>The new color after the modification.</returns>
        public Color AddXyz(float x = 0, float y = 0, float z = 0)
        {
            (float cX, float cY, float cZ) = color.Xyz;
            return Color.FromXyz(cX + x, cY + y, cZ + z, color.A);
        }

        /// <summary>
        /// Multiplies the XYZ values of this color with the specified values.
        /// </summary>
        /// <param name="x">The value to multiply X with.</param>
        /// <param name="y">The value to multiply Y with.</param>
        /// <param name="z">The value to multiply Z with.</param>
        /// <returns>The new color after the modification.</returns>
        public Color MultiplyXyz(float x = 1, float y = 1, float z = 1)
        {
            (float cX, float cY, float cZ) = color.Xyz;
            return Color.FromXyz(cX * x, cY * y, cZ * z, color.A);
        }

        #endregion
    }

    extension(Color)
    {
        #region Factory

        /// <summary>
        /// Creates a new <see cref="Color"/> from XYZ values (D65).
        /// </summary>
        /// <param name="x">The X component value in the range [0..95.046].</param>
        /// <param name="y">The Y component value in the range [0..100].</param>
        /// <param name="z">The Z component value in the range [0..108.906].</param>
        /// <param name="alpha">The alpha component value in the range [0..1].</param>
        /// <returns>The color created from the values.</returns>
        public static Color FromXyz(float x, float y, float z, float alpha = 1.0f)
            => Color.FromVector128(RgbFromXyz(Vector128.Create(0, x, y, z)).WithElement(0, alpha));

        #endregion
    }

    #region Helper

    // The components are in lanes 1 to 3, lane 0 is ignored and returned as 0
    internal static Vector128<float> XyzFromRgb(Vector128<float> argb)
    {
        Vector128<float> curved = Pow((argb + Vector128.Create(0.055f)) * (1.0f / 1.055f), 2.4f);
        Vector128<float> linear = Vector128.ConditionalSelect(Vector128.GreaterThan(argb, Vector128.Create(0.04045f)), curved, argb * (1.0f / 12.92f));

        return (TO_XYZ_R * Broadcast(linear, 1)) + (TO_XYZ_G * Broadcast(linear, 2)) + (TO_XYZ_B * Broadcast(linear, 3));
    }

    internal static Vector128<float> RgbFromXyz(Vector128<float> xyz)
    {
        Vector128<float> linear = (TO_RGB_X * Broadcast(xyz, 1)) + (TO_RGB_Y * Broadcast(xyz, 2)) + (TO_RGB_Z * Broadcast(xyz, 3));

        Vector128<float> curved = (Pow(linear, 1.0f / 2.4f) * 1.055f) - Vector128.Create(0.055f);
        return Vector128.ConditionalSelect(Vector128.GreaterThan(linear, Vector128.Create(0.0031308f)), curved, linear * 12.92f);
    }

    // Only valid for positive values, the caller replaces the others
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> Pow(Vector128<float> values, float exponent) => Vector128.Exp(Vector128.Log(values) * exponent);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> Broadcast(Vector128<float> vector, int lane) => Vector128.Shuffle(vector, Vector128.Create(lane));

    #endregion
}
