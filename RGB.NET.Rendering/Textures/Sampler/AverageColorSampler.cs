using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a sampler averaging colors.
/// </summary>
/// <remarks>
/// The colors are weighted by their alpha, so transparent pixels make the result more transparent, but not darker.
/// The components are averaged separately, which is not ideal in cases where very different colors are combined.
/// </remarks>
public sealed class AverageColorSampler : ISampler<Color>
{
    #region Methods

    /// <inheritdoc />
    public Color Sample(SamplerInfo<Color> info)
    {
        int count = info.Width * info.Height;
        if (count == 0) return Color.Transparent;

        // Rows are summed as floats, the total as doubles to keep big regions precise
        double a = 0, r = 0, g = 0, b = 0;
        for (int y = 0; y < info.Height; y++)
        {
            Vector128<float> sum = Sum(info[y]);
            a += sum.GetElement(0);
            r += sum.GetElement(1);
            g += sum.GetElement(2);
            b += sum.GetElement(3);
        }

        if (a <= 0) return Color.Transparent;

        return new Color((float)(a / count), (float)(r / a), (float)(g / a), (float)(b / a));
    }

    // The sum of the alpha and of the other components multiplied with it
    private static Vector128<float> Sum(ReadOnlySpan<Color> colors)
    {
        ref float data = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(colors));

        int i = 0;
        Vector128<float> sum = Vector128<float>.Zero;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> sum256 = Vector256<float>.Zero;
            for (; i <= (colors.Length - 2); i += 2)
                sum256 += Premultiply(Vector256.LoadUnsafe(ref data, (nuint)(i * 4)));

            sum = sum256.GetLower() + sum256.GetUpper();
        }

        // A color is exactly one Vector128, so this is the tail and the fallback in one
        for (; i < colors.Length; i++)
            sum += Premultiply(colors[i].AsVector128());

        return sum;
    }

    // Replaces the alpha with 1 and multiplies everything with the alpha
    private static Vector128<float> Premultiply(Vector128<float> color)
        => color.WithElement(0, 1) * Vector128.Shuffle(color, Vector128.Create(0, 0, 0, 0));

    private static Vector256<float> Premultiply(Vector256<float> colors)
        => Vector256.ConditionalSelect(Vector256.Create(-1, 0, 0, 0, -1, 0, 0, 0).AsSingle(), Vector256<float>.One, colors)
         * Vector256.Shuffle(colors, Vector256.Create(0, 0, 0, 0, 4, 4, 4, 4));

    #endregion
}
