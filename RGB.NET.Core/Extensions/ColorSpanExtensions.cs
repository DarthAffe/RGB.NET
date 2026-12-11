// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HPPH;

namespace RGB.NET.Core;

/// <summary>
/// Offers vectorized extensions for spans of <see cref="Color"/>.
/// </summary>
public static class ColorSpanExtensions
{
    #region Constants

    private const int CONVERSION_BUFFER_SIZE = 256;

    #endregion

    #region Methods

    /// <param name="source">The colors to convert.</param>
    extension(ReadOnlySpan<Color> source)
    {
        /// <summary>
        /// Converts the colors to <see cref="ColorBGRA"/>.
        /// </summary>
        /// <remarks>
        /// The components are rounded to the nearest byte value, the same way <see cref="Color.ToColorBGRA"/> does.
        /// </remarks>
        /// <param name="destination">The buffer to write to. Needs at least as many elements as <paramref name="source"/>.</param>
        /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>.</exception>
        public void ToColorBGRA(Span<ColorBGRA> destination)
        {
            if (destination.Length < source.Length) throw new ArgumentException("The destination is shorter than the source.", nameof(destination));

            ref float src = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(source));
            ref byte dst = ref Unsafe.As<ColorBGRA, byte>(ref MemoryMarshal.GetReference(destination));

            int i = 0;
            if (Vector256.IsHardwareAccelerated)
            {
                for (; i <= (source.Length - 8); i += 8)
                {
                    ref float colors = ref Unsafe.Add(ref src, i * 4);
                    Vector256<ushort> lower = Vector256.Narrow(ToByteRange(Vector256.LoadUnsafe(ref colors)), ToByteRange(Vector256.LoadUnsafe(ref colors, 8)));
                    Vector256<ushort> upper = Vector256.Narrow(ToByteRange(Vector256.LoadUnsafe(ref colors, 16)), ToByteRange(Vector256.LoadUnsafe(ref colors, 24)));
                    Vector256<byte> argb = Vector256.Narrow(lower, upper);

                    Vector256.Shuffle(argb, Vector256.Create((byte)3, 2, 1, 0, 7, 6, 5, 4, 11, 10, 9, 8, 15, 14, 13, 12,
                                                             19, 18, 17, 16, 23, 22, 21, 20, 27, 26, 25, 24, 31, 30, 29, 28))
                             .StoreUnsafe(ref dst, (nuint)(i * 4));
                }
            }

            if (Vector128.IsHardwareAccelerated)
            {
                for (; i <= (source.Length - 4); i += 4)
                {
                    ref float colors = ref Unsafe.Add(ref src, i * 4);
                    Vector128<ushort> lower = Vector128.Narrow(ToByteRange(Vector128.LoadUnsafe(ref colors)), ToByteRange(Vector128.LoadUnsafe(ref colors, 4)));
                    Vector128<ushort> upper = Vector128.Narrow(ToByteRange(Vector128.LoadUnsafe(ref colors, 8)), ToByteRange(Vector128.LoadUnsafe(ref colors, 12)));
                    Vector128<byte> argb = Vector128.Narrow(lower, upper);

                    Vector128.Shuffle(argb, Vector128.Create((byte)3, 2, 1, 0, 7, 6, 5, 4, 11, 10, 9, 8, 15, 14, 13, 12))
                             .StoreUnsafe(ref dst, (nuint)(i * 4));
                }
            }

            for (; i < source.Length; i++)
                destination[i] = source[i].ToColorBGRA();
        }

        /// <summary>
        /// Converts the colors to the HPPH color <typeparamref name="T"/>.
        /// </summary>
        /// <remarks>
        /// The components are rounded to the nearest byte value, the same way <see cref="Color.ToColorBGRA"/> does.
        /// </remarks>
        /// <typeparam name="T">The color type to convert to.</typeparam>
        /// <param name="destination">The buffer to write to. Needs at least as many elements as <paramref name="source"/>.</param>
        /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>.</exception>
        public void ToColor<T>(Span<T> destination)
            where T : unmanaged, IColor<T>
        {
            if (destination.Length < source.Length) throw new ArgumentException("The destination is shorter than the source.", nameof(destination));

            if (Unsafe.SizeOf<T>() == Unsafe.SizeOf<ColorBGRA>())
            {
                Span<ColorBGRA> bgra = MemoryMarshal.Cast<T, ColorBGRA>(destination[..source.Length]);
                source.ToColorBGRA(bgra);
                bgra.ConvertInPlace<ColorBGRA, T>();
            }
            else
            {
                Span<ColorBGRA> buffer = stackalloc ColorBGRA[CONVERSION_BUFFER_SIZE];
                for (int i = 0; i < source.Length; i += CONVERSION_BUFFER_SIZE)
                {
                    ReadOnlySpan<Color> chunk = source.Slice(i, Math.Min(CONVERSION_BUFFER_SIZE, source.Length - i));
                    chunk.ToColorBGRA(buffer);
                    buffer[..chunk.Length].Convert(destination[i..]);
                }
            }
        }
    }

    /// <param name="colors">The colors to modify.</param>
    extension(Span<Color> colors)
    {
        /// <summary>
        /// Multiplies the red, green and blue components of the colors with the specified factor.
        /// </summary>
        /// <remarks>
        /// Alpha stays untouched.
        /// The results are clamped to [0..1].
        /// </remarks>
        /// <param name="factor">The factor to multiply with.</param>
        public void Multiply(float factor) => MultiplyComponents(colors, Vector128.Create(1.0f, factor, factor, factor));

        /// <summary>
        /// Multiplies the alpha component of the colors with the specified factor.
        /// </summary>
        /// <remarks>
        /// Red, green and blue stay untouched.
        /// The results are clamped to [0..1].
        /// </remarks>
        /// <param name="factor">The factor to multiply with.</param>
        public void MultiplyAlpha(float factor) => MultiplyComponents(colors, Vector128.Create(factor, 1.0f, 1.0f, 1.0f));
    }

    private static void MultiplyComponents(Span<Color> colors, Vector128<float> factors)
    {
        ref float data = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(colors));

        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> factors256 = Vector256.Create(factors, factors);
            for (; i <= (colors.Length - 2); i += 2)
            {
                ref float color = ref Unsafe.Add(ref data, i * 4);
                Vector256.Min(Vector256.MaxNumber(Vector256.LoadUnsafe(ref color) * factors256, Vector256<float>.Zero), Vector256<float>.One).StoreUnsafe(ref color);
            }
        }

        // A color is exactly one Vector128, so this is the tail and the fallback in one
        for (; i < colors.Length; i++)
        {
            ref float color = ref Unsafe.Add(ref data, i * 4);
            Vector128.Min(Vector128.MaxNumber(Vector128.LoadUnsafe(ref color) * factors, Vector128<float>.Zero), Vector128<float>.One).StoreUnsafe(ref color);
        }
    }

    // NaN becomes 0, everything else is truncated like the scalar (byte)((p * 255) + 0.5)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> ToByteRange(Vector256<float> values)
        => Vector256.Min(Vector256.Max(Vector256.ConvertToInt32((values * 255.0f) + Vector256.Create(0.5f)), Vector256<int>.Zero), Vector256.Create(255)).AsUInt32();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> ToByteRange(Vector128<float> values)
        => Vector128.Min(Vector128.Max(Vector128.ConvertToInt32((values * 255.0f) + Vector128.Create(0.5f)), Vector128<int>.Zero), Vector128.Create(255)).AsUInt32();

    #endregion
}
