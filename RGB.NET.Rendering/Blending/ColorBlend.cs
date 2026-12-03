// ReSharper disable MemberCanBePrivate.Global

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Offers methods to blend colors with a <see cref="BlendMode"/>.
/// </summary>
/// <remarks>
/// The modes mixing channels (<see cref="BlendMode.Add"/> to <see cref="BlendMode.Darken"/>) only mix where the destination is opaque.
/// Over a transparent destination the source shows as it is.
/// </remarks>
public static class ColorBlend
{
    #region Methods

    /// <summary>
    /// Blends the source color into the destination color.
    /// </summary>
    /// <param name="mode">The mode to blend with.</param>
    /// <param name="destination">The color to blend into. It's replaced with the result.</param>
    /// <param name="source">The color to blend.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a valid <see cref="BlendMode"/>.</exception>
    public static void Apply(BlendMode mode, ref Color destination, in Color source)
    {
        switch (mode)
        {
            case BlendMode.Normal: destination = Normal.Blend(destination, source); break;
            case BlendMode.Replace: destination = source; break;
            case BlendMode.Add: destination = Mixed<Add>.Blend(destination, source); break;
            case BlendMode.Multiply: destination = Mixed<Multiply>.Blend(destination, source); break;
            case BlendMode.Screen: destination = Mixed<Screen>.Blend(destination, source); break;
            case BlendMode.Lighten: destination = Mixed<Lighten>.Blend(destination, source); break;
            case BlendMode.Darken: destination = Mixed<Darken>.Blend(destination, source); break;
            default: throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }

    /// <summary>
    /// Blends the source colors into the destination colors, each into the one at the same index.
    /// </summary>
    /// <param name="mode">The mode to blend with.</param>
    /// <param name="destination">The colors to blend into. They're replaced with the results.</param>
    /// <param name="source">The colors to blend.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a valid <see cref="BlendMode"/>.</exception>
    public static void Apply(BlendMode mode, Span<Color> destination, ReadOnlySpan<Color> source)
    {
        if (destination.Length < source.Length) throw new ArgumentException("The destination is shorter than the source.", nameof(destination));

        switch (mode)
        {
            // opaque colors simply replace what's below
            case BlendMode.Normal when IsOpaque(source): source.CopyTo(destination); break;
            case BlendMode.Normal: Apply<Normal>(destination, source); break;
            case BlendMode.Replace: source.CopyTo(destination); break;
            case BlendMode.Add: Apply<Mixed<Add>>(destination, source); break;
            case BlendMode.Multiply: Apply<Mixed<Multiply>>(destination, source); break;
            case BlendMode.Screen: Apply<Mixed<Screen>>(destination, source); break;
            case BlendMode.Lighten: Apply<Mixed<Lighten>>(destination, source); break;
            case BlendMode.Darken: Apply<Mixed<Darken>>(destination, source); break;
            default: throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }

    /// <summary>
    /// Blends the source colors into the destination colors at the specified indices.
    /// </summary>
    /// <param name="mode">The mode to blend with.</param>
    /// <param name="destination">The colors to blend into.</param>
    /// <param name="indices">The index in <paramref name="destination"/> of every source color.</param>
    /// <param name="source">The colors to blend.</param>
    internal static void Apply(BlendMode mode, Span<Color> destination, ReadOnlySpan<int> indices, ReadOnlySpan<Color> source)
    {
        if (indices.Length < source.Length) throw new ArgumentException("There are less indices than source colors.", nameof(indices));

        switch (mode)
        {
            case BlendMode.Normal when IsOpaque(source): Apply<Replace>(destination, indices, source); break;
            case BlendMode.Normal: Apply<Normal>(destination, indices, source); break;
            case BlendMode.Replace: Apply<Replace>(destination, indices, source); break;
            case BlendMode.Add: Apply<Mixed<Add>>(destination, indices, source); break;
            case BlendMode.Multiply: Apply<Mixed<Multiply>>(destination, indices, source); break;
            case BlendMode.Screen: Apply<Mixed<Screen>>(destination, indices, source); break;
            case BlendMode.Lighten: Apply<Mixed<Lighten>>(destination, indices, source); break;
            case BlendMode.Darken: Apply<Mixed<Darken>>(destination, indices, source); break;
            default: throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }

    private static void Apply<TBlend>(Span<Color> destination, ReadOnlySpan<Color> source)
        where TBlend : struct, IBlend
    {
        for (int i = 0; i < source.Length; i++)
        {
            ref Color color = ref destination[i];
            color = TBlend.Blend(color, source[i]);
        }
    }

    private static void Apply<TBlend>(Span<Color> destination, ReadOnlySpan<int> indices, ReadOnlySpan<Color> source)
        where TBlend : struct, IBlend
    {
        for (int i = 0; i < source.Length; i++)
        {
            ref Color color = ref destination[indices[i]];
            color = TBlend.Blend(color, source[i]);
        }
    }

    // NaN isn't opaque, so it still takes the blend
    private static bool IsOpaque(ReadOnlySpan<Color> colors)
    {
        ref float data = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(colors));

        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            // two colors per vector, the alphas are element 0 and 4
            for (; i <= (colors.Length - 2); i += 2)
                if ((Vector256.GreaterThanOrEqual(Vector256.LoadUnsafe(ref data, (nuint)(i * 4)), Vector256<float>.One).ExtractMostSignificantBits() & 0x11) != 0x11)
                    return false;
        }

        for (; i < colors.Length; i++)
            if (!(colors[i].A >= 1))
                return false;

        return true;
    }

    #endregion

    #region Blends

    private interface IBlend
    {
        static abstract Color Blend(in Color destination, in Color source);
    }

    private interface IMix
    {
        static abstract Vector128<float> Mix(Vector128<float> background, Vector128<float> foreground);
    }

    private readonly struct Normal : IBlend
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Color Blend(in Color destination, in Color source) => Color.Blend(destination, source);
    }

    private readonly struct Replace : IBlend
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Color Blend(in Color destination, in Color source) => source;
    }

    private readonly struct Mixed<TMix> : IBlend
        where TMix : struct, IMix
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Color Blend(in Color destination, in Color source)
        {
            float alpha = source.A;
            if (alpha <= 0) return destination;

            Vector128<float> background = destination.AsVector128();
            Vector128<float> foreground = source.AsVector128();
            Vector128<float> mixed = TMix.Mix(background, foreground);

            float backgroundAlpha = destination.A;
            Vector128<float> color = (foreground * (1.0f - backgroundAlpha)) + (mixed * backgroundAlpha);

            // source-over with the mixed color
            float backgroundWeight = backgroundAlpha * (1.0f - alpha);
            float resultAlpha = alpha + backgroundWeight;
            Vector128<float> blended = ((color * alpha) + (background * backgroundWeight)) * (1.0f / resultAlpha);
            return Color.FromVector128(blended.WithElement(0, resultAlpha));
        }
    }

    private readonly struct Add : IMix
    {
        public static Vector128<float> Mix(Vector128<float> background, Vector128<float> foreground) => Vector128.Min(background + foreground, Vector128<float>.One);
    }

    private readonly struct Multiply : IMix
    {
        public static Vector128<float> Mix(Vector128<float> background, Vector128<float> foreground) => background * foreground;
    }

    private readonly struct Screen : IMix
    {
        public static Vector128<float> Mix(Vector128<float> background, Vector128<float> foreground) => (background + foreground) - (background * foreground);
    }

    private readonly struct Lighten : IMix
    {
        public static Vector128<float> Mix(Vector128<float> background, Vector128<float> foreground) => Vector128.Max(background, foreground);
    }

    private readonly struct Darken : IMix
    {
        public static Vector128<float> Mix(Vector128<float> background, Vector128<float> foreground) => Vector128.Min(background, foreground);
    }

    #endregion
}
