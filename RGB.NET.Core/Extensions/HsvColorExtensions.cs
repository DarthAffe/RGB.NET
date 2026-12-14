// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Runtime.Intrinsics;

namespace RGB.NET.Core;

/// <summary>
/// Offers extensions for <see cref="Color"/> to work in the HSV color space.
/// </summary>
public static class HsvColorExtensions
{
    #region Constants

    // n per component (A, R, G, B), alpha is replaced afterwards
    private static readonly Vector128<float> HSV_OFFSETS = Vector128.Create(0.0f, 5.0f, 3.0f, 1.0f);

    #endregion

    /// <param name="color">The color.</param>
    extension(Color color)
    {
        #region Properties & Fields

        /// <summary>
        /// Gets the hue component value (HSV color space) of this <see cref="Color"/> as degree in the range [0..360).
        /// </summary>
        public float Hue => color.Hsv.hue;

        /// <summary>
        /// Gets the saturation component value (HSV color space) of this <see cref="Color"/> in the range [0..1].
        /// </summary>
        public float Saturation => color.Hsv.saturation;

        /// <summary>
        /// Gets the value component value (HSV color space) of this <see cref="Color"/> in the range [0..1].
        /// </summary>
        public float Value => color.Hsv.value;

        /// <summary>
        /// Gets the hue, saturation and value component values (HSV color space) of this <see cref="Color"/>.
        /// Hue as degree in the range [0..360).
        /// Saturation in the range [0..1].
        /// Value in the range [0..1].
        /// </summary>
        public (float hue, float saturation, float value) Hsv => CalculateHsvFromRgb(color.R, color.G, color.B);

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified hue.
        /// </summary>
        /// <param name="hue">The new hue as degree. It is wrapped into [0..360).</param>
        /// <returns>The new color.</returns>
        public Color WithHue(float hue)
        {
            (float _, float saturation, float value) = color.Hsv;
            return Color.FromHsv(hue, saturation, value, color.A);
        }

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified saturation.
        /// </summary>
        /// <param name="saturation">The new saturation in the range [0..1].</param>
        /// <returns>The new color.</returns>
        public Color WithSaturation(float saturation)
        {
            (float hue, float _, float value) = color.Hsv;
            return Color.FromHsv(hue, saturation, value, color.A);
        }

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified value.
        /// </summary>
        /// <param name="value">The new value in the range [0..1].</param>
        /// <returns>The new color.</returns>
        public Color WithValue(float value)
        {
            (float hue, float saturation, float _) = color.Hsv;
            return Color.FromHsv(hue, saturation, value, color.A);
        }

        /// <summary>
        /// Adds the specified HSV values to this color.
        /// </summary>
        /// <remarks>
        /// Hue is wrapped into [0..360), saturation and value are clamped to [0..1].
        /// </remarks>
        /// <param name="hue">The hue value to add.</param>
        /// <param name="saturation">The saturation value to add.</param>
        /// <param name="value">The value value to add.</param>
        /// <returns>The new color after the modification.</returns>
        public Color AddHsv(float hue = 0, float saturation = 0, float value = 0)
        {
            (float cHue, float cSaturation, float cValue) = color.Hsv;
            return Color.FromHsv(cHue + hue, cSaturation + saturation, cValue + value, color.A);
        }

        /// <summary>
        /// Multiplies the HSV values of this color with the specified values.
        /// </summary>
        /// <remarks>
        /// Hue is wrapped into [0..360), saturation and value are clamped to [0..1].
        /// </remarks>
        /// <param name="hue">The value to multiply the hue with.</param>
        /// <param name="saturation">The value to multiply the saturation with.</param>
        /// <param name="value">The value to multiply the value with.</param>
        /// <returns>The new color after the modification.</returns>
        public Color MultiplyHsv(float hue = 1, float saturation = 1, float value = 1)
        {
            (float cHue, float cSaturation, float cValue) = color.Hsv;
            return Color.FromHsv(cHue * hue, cSaturation * saturation, cValue * value, color.A);
        }

        #endregion
    }

    extension(Color)
    {
        #region Factory

        /// <summary>
        /// Creates a new <see cref="Color"/> from HSV values.
        /// </summary>
        /// <param name="hue">The hue as degree. It is wrapped into [0..360), NaN and infinity are taken as 0.</param>
        /// <param name="saturation">The saturation in the range [0..1].</param>
        /// <param name="value">The value in the range [0..1].</param>
        /// <param name="alpha">The alpha component value in the range [0..1].</param>
        /// <returns>The color created from the values.</returns>
        public static Color FromHsv(float hue, float saturation, float value, float alpha = 1.0f)
        {
            saturation = saturation.Clamp(0, 1);
            value = value.Clamp(0, 1);

            // f(n) = v - (v * s * max(0, min(k, 4 - k, 1))) with k = (n + (h / 60)) mod 6 and n = 5, 3, 1 for r, g, b
            float h6 = float.IsFinite(hue) ? hue * (1.0f / 60.0f) : 0;
            h6 -= 6.0f * MathF.Floor(h6 * (1.0f / 6.0f));

            Vector128<float> six = Vector128.Create(6.0f);
            Vector128<float> k = HSV_OFFSETS + Vector128.Create(h6);
            k = Vector128.ConditionalSelect(Vector128.GreaterThanOrEqual(k, six), k - six, k);

            // k is never NaN here, so the native min/max behave the same on every platform
            Vector128<float> x = Vector128.MinNative(Vector128.MinNative(k, Vector128.Create(4.0f) - k), Vector128<float>.One);
            x = Vector128.MaxNative(x, Vector128<float>.Zero);

            Vector128<float> argb = Vector128.Create(value) - (Vector128.Create(value * saturation) * x);
            return Color.FromVector128Unclamped(argb.WithElement(0, alpha.Clamp(0, 1)));
        }

        #endregion
    }

    #region Helper

    private static (float h, float s, float v) CalculateHsvFromRgb(float r, float g, float b)
    {
        float max = Math.Max(Math.Max(r, g), b);
        float min = Math.Min(Math.Min(r, g), b);
        float delta = max - min;
        if (delta < FloatExtensions.TOLERANCE) return (0, 0, max);

        // Max is exactly one of the components, so they can be compared exactly
        float hue;
        if (max == r)
            hue = (g - b) / delta;
        else if (max == g)
            hue = 2.0f + ((b - r) / delta);
        else
            hue = 4.0f + ((r - g) / delta);

        hue *= 60.0f;
        if (hue < 0) hue += 360.0f;

        // Tiny negative hues round to 360
        if (hue >= 360.0f) hue = 0;

        return (hue, delta / max, max);
    }

    #endregion
}
