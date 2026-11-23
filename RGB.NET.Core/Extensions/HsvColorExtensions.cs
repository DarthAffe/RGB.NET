// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Core;

/// <summary>
/// Offers extensions for <see cref="Color"/> to work in the HSV color space.
/// </summary>
public static class HsvColorExtensions
{
    /// <param name="color">The color.</param>
    extension(Color color)
    {
        #region Properties & Fields

        /// <summary>
        /// Gets the hue component value (HSV color space) of this <see cref="Color"/> as degree in the range [0..360].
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
        /// Hue as degree in the range [0..360].
        /// Saturation in the range [0..1].
        /// Value in the range [0..1].
        /// </summary>
        public (float hue, float saturation, float value) Hsv => CalculateHsvFromRgb(color.R, color.G, color.B);

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of this <see cref="Color"/> with the specified hue.
        /// </summary>
        /// <param name="hue">The new hue as degree. It's wrapped into [0..360].</param>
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
        /// Adds the specified HSV values to this color. Hue is wrapped into [0..360], saturation and value are clamped to [0..1].
        /// </summary>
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
        /// Multiplies the HSV values of this color with the specified values. Hue is wrapped into [0..360], saturation and value are clamped to [0..1].
        /// </summary>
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
        /// <param name="hue">The hue as degree. It's wrapped into [0..360].</param>
        /// <param name="saturation">The saturation in the range [0..1].</param>
        /// <param name="value">The value in the range [0..1].</param>
        /// <param name="a">The alpha component value in the range [0..1].</param>
        /// <returns>The color created from the values.</returns>
        public static Color FromHsv(float hue, float saturation, float value, float a = 1.0f)
        {
            (float r, float g, float b) = CalculateRgbFromHsv(hue, saturation, value);
            return new Color(a, r, g, b);
        }

        #endregion
    }

    #region Helper

    private static (float h, float s, float v) CalculateHsvFromRgb(float r, float g, float b)
    {
        if (r.EqualsInTolerance(g) && g.EqualsInTolerance(b)) return (0, 0, r);

        float min = Math.Min(Math.Min(r, g), b);
        float max = Math.Max(Math.Max(r, g), b);

        float hue;
        if (max.EqualsInTolerance(min))
            hue = 0;
        else if (max.EqualsInTolerance(r)) // r is max
            hue = (g - b) / (max - min);
        else if (max.EqualsInTolerance(g)) // g is max
            hue = 2.0f + ((b - r) / (max - min));
        else // b is max
            hue = 4.0f + ((r - g) / (max - min));

        hue *= 60.0f;
        hue = hue.Wrap(0, 360);

        float saturation = max.EqualsInTolerance(0) ? 0 : 1.0f - (min / max);
        float value = Math.Max(r, Math.Max(g, b));

        return (hue, saturation, value);
    }

    private static (float r, float g, float b) CalculateRgbFromHsv(float h, float s, float v)
    {
        h = h.Wrap(0, 360);
        s = s.Clamp(0, 1);
        v = v.Clamp(0, 1);

        if (s <= 0.0)
            return (v, v, v);

        float hh = h / 60.0f;
        int i = (int)hh;
        float ff = hh - i;
        float p = v * (1.0f - s);
        float q = v * (1.0f - (s * ff));
        float t = v * (1.0f - (s * (1.0f - ff)));

        return i switch
        {
            0 => (v, t, p),
            1 => (q, v, p),
            2 => (p, v, t),
            3 => (p, q, v),
            4 => (t, p, v),
            _ => (v, p, q)
        };
    }

    #endregion
}
