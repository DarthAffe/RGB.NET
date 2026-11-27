// ReSharper disable MemberCanBePrivate.Global

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Offers methods to blend colors with a <see cref="BlendMode"/>.
/// </summary>
public static class ColorBlend
{
    #region Methods

    /// <summary>
    /// Blends the source color into the destination color.
    /// </summary>
    /// <remarks>
    /// The modes mixing channels (<see cref="BlendMode.Add"/> to <see cref="BlendMode.Darken"/>) only mix where the destination is opaque.
    /// Over a transparent destination the source shows as it is.
    /// </remarks>
    /// <param name="mode">The mode to blend with.</param>
    /// <param name="destination">The color to blend into. It's replaced with the result.</param>
    /// <param name="source">The color to blend.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a valid <see cref="BlendMode"/>.</exception>
    public static void Apply(BlendMode mode, ref Color destination, in Color source)
    {
        switch (mode)
        {
            case BlendMode.Normal:
                destination = Color.Blend(destination, source);
                return;

            case BlendMode.Replace:
                destination = source;
                return;
        }

        Vector128<float> background = destination.AsVector128();
        Vector128<float> foreground = source.AsVector128();
        Vector128<float> mixed = mode switch
        {
            BlendMode.Add => Vector128.Min(background + foreground, Vector128<float>.One),
            BlendMode.Multiply => background * foreground,
            BlendMode.Screen => (background + foreground) - (background * foreground),
            BlendMode.Lighten => Vector128.Max(background, foreground),
            BlendMode.Darken => Vector128.Min(background, foreground),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
        };

        float alpha = source.A;
        if (alpha <= 0) return;

        float backgroundAlpha = destination.A;
        Vector128<float> color = (foreground * (1.0f - backgroundAlpha)) + (mixed * backgroundAlpha);

        // source-over with the mixed color
        float backgroundWeight = backgroundAlpha * (1.0f - alpha);
        float resultAlpha = alpha + backgroundWeight;
        Vector128<float> blended = ((color * alpha) + (background * backgroundWeight)) * (1.0f / resultAlpha);
        destination = FromVector128Clamped(blended.WithElement(0, resultAlpha));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Color FromVector128Clamped(Vector128<float> vector)
        => Unsafe.BitCast<Vector128<float>, Color>(Vector128.Min(Vector128.Max(vector, Vector128<float>.Zero), Vector128<float>.One));

    #endregion
}
