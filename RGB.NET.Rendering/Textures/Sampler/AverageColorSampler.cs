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
/// Averages all components (A, R, G, B) separately, which is not ideal in cases where very different colors are combined.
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

        return new Color((float)(a / count), (float)(r / count), (float)(g / count), (float)(b / count));
    }

    private static Vector128<float> Sum(ReadOnlySpan<Color> colors)
    {
        ref float data = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(colors));

        int i = 0;
        Vector128<float> sum = Vector128<float>.Zero;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> sum256 = Vector256<float>.Zero;
            for (; i <= (colors.Length - 2); i += 2)
                sum256 += Vector256.LoadUnsafe(ref data, (nuint)(i * 4));

            sum = sum256.GetLower() + sum256.GetUpper();
        }

        // A color is exactly one Vector128, so this is the tail and the fallback in one
        for (; i < colors.Length; i++)
            sum += colors[i].AsVector128();

        return sum;
    }

    #endregion
}
