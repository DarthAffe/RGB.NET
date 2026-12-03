using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace RGB.NET.Rendering;

/// <summary>
/// Hashes grid points for the built-in noises.
/// </summary>
/// <remarks>
/// The vector version gives the same bits as the scalar one.
/// </remarks>
internal static class NoiseHash
{
    #region Constants

    private const int PRIME_X = 374761393;
    private const int PRIME_Y = 668265263;
    private const int PRIME_SEED = 1442695041;

    #endregion

    #region Methods

    public static int GetSeedTerm(int seed) => unchecked(seed * PRIME_SEED);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Get(int x, int y, int seedTerm)
    {
        uint h = unchecked((uint)((x * PRIME_X) + (y * PRIME_Y) + seedTerm));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return h ^ (h >> 16);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<uint> Get(Vector256<int> x, Vector256<int> y, Vector256<int> seedTerm)
    {
        Vector256<uint> h = ((x * Vector256.Create(PRIME_X)) + (y * Vector256.Create(PRIME_Y)) + seedTerm).AsUInt32();
        h = (h ^ Vector256.ShiftRightLogical(h, 13)) * Vector256.Create(1274126177u);
        return h ^ Vector256.ShiftRightLogical(h, 16);
    }

    public static void ThrowIfTooShort(ReadOnlySpan<float> x, ReadOnlySpan<float> y, Span<float> results)
    {
        if (y.Length < x.Length) throw new ArgumentException("There are less y-coordinates than x-coordinates.", nameof(y));
        if (results.Length < x.Length) throw new ArgumentException("The results are shorter than the coordinates.", nameof(results));
    }

    #endregion
}
