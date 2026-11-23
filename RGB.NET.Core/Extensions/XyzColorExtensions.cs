// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Core;

/// <summary>
/// Offers extensions for <see cref="Color"/> to work in the XYZ color space.
/// </summary>
public static class XyzColorExtensions
{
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
        public (float x, float y, float z) Xyz => CalculateXyzFromRgb(color.R, color.G, color.B);

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified XYZ values. Components that are <c>null</c> are kept.
        /// </summary>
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
        /// <param name="a">The alpha component value in the range [0..1].</param>
        /// <returns>The color created from the values.</returns>
        public static Color FromXyz(float x, float y, float z, float a = 1.0f)
        {
            (float r, float g, float b) = CalculateRgbFromXyz(x, y, z);
            return new Color(a, r, g, b);
        }

        #endregion
    }

    #region Helper

    internal static (float x, float y, float z) CalculateXyzFromRgb(float r, float g, float b)
    {
        r = ((r > 0.04045f) ? MathF.Pow(((r + 0.055f) / 1.055f), 2.4f) : (r / 12.92f)) * 100.0f;
        g = ((g > 0.04045f) ? MathF.Pow(((g + 0.055f) / 1.055f), 2.4f) : (g / 12.92f)) * 100.0f;
        b = ((b > 0.04045f) ? MathF.Pow(((b + 0.055f) / 1.055f), 2.4f) : (b / 12.92f)) * 100.0f;

        float x = (r * 0.4123907993f) + (g * 0.3575843394f) + (b * 0.1804807884f);
        float y = (r * 0.2126390059f) + (g * 0.7151686788f) + (b * 0.07219231536f);
        float z = (r * 0.01933081872f) + (g * 0.1191947798f) + (b * 0.9505321522f);

        return (x, y, z);
    }

    internal static (float r, float g, float b) CalculateRgbFromXyz(float x, float y, float z)
    {
        const float INVERSE_EXPONENT = 1.0f / 2.4f;

        x /= 100.0f;
        y /= 100.0f;
        z /= 100.0f;

        float r = (x * 3.240969942f) + (y * -1.537383178f) + (z * -0.4986107603f);
        float g = (x * -0.9692436363f) + (y * 1.875967502f) + (z * 0.04155505741f);
        float b = (x * 0.0556300797f) + (y * -0.2039769589f) + (z * 1.056971514f);

        r = ((r > 0.0031308f) ? ((1.055f * (MathF.Pow(r, INVERSE_EXPONENT))) - 0.055f) : (12.92f * r));
        g = ((g > 0.0031308f) ? ((1.055f * (MathF.Pow(g, INVERSE_EXPONENT))) - 0.055f) : (12.92f * g));
        b = ((b > 0.0031308f) ? ((1.055f * (MathF.Pow(b, INVERSE_EXPONENT))) - 0.055f) : (12.92f * b));

        return (r, g, b);
    }

    #endregion
}
