// ReSharper disable MemberCanBePrivate.Global

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents Perlin noise: a random direction at every grid point, smoothly interpolated in between.
/// </summary>
/// <remarks>
/// It forms organic, cloud-like shapes without a visible grid.
/// </remarks>
public sealed class PerlinNoise : INoise
{
    #region Constants

    private const float DIAGONAL = 0.70710677f;

    // The raw noise is in [-0.71..0.71], this gives it about the spread of ValueNoise
    private const float SPREAD = 1.0625f;

    #endregion

    #region Properties & Fields

    private readonly int _seedTerm;

    /// <summary>
    /// Gets the seed of the noise.
    /// </summary>
    /// <remarks>
    /// Different seeds give different patterns.
    /// </remarks>
    public int Seed { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PerlinNoise"/> class.
    /// </summary>
    /// <param name="seed">The seed of the noise.</param>
    public PerlinNoise(int seed = 0)
    {
        this.Seed = seed;
        this._seedTerm = NoiseHash.GetSeedTerm(seed);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public float GetValue(int cellX, int cellY, float x, float y)
    {
        float floorX = MathF.Floor(x);
        float floorY = MathF.Floor(y);
        int gridX = unchecked(cellX + (int)floorX);
        int gridY = unchecked(cellY + (int)floorY);
        float tx = x - floorX;
        float ty = y - floorY;
        float sx = Fade(tx);
        float sy = Fade(ty);

        float topLeft = GetCornerValue(gridX, gridY, tx, ty);
        float topRight = GetCornerValue(gridX + 1, gridY, tx - 1, ty);
        float bottomLeft = GetCornerValue(gridX, gridY + 1, tx, ty - 1);
        float bottomRight = GetCornerValue(gridX + 1, gridY + 1, tx - 1, ty - 1);

        float top = topLeft + ((topRight - topLeft) * sx);
        float bottom = bottomLeft + ((bottomRight - bottomLeft) * sx);
        return 0.5f + ((top + ((bottom - top) * sy)) * SPREAD);
    }

    /// <inheritdoc />
    public void GetValues(int cellX, int cellY, ReadOnlySpan<float> x, ReadOnlySpan<float> y, Span<float> results)
    {
        NoiseHash.ThrowIfTooShort(x, y, results);

        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<int> cellXVector = Vector256.Create(cellX);
            Vector256<int> cellYVector = Vector256.Create(cellY);
            Vector256<int> seedTerm = Vector256.Create(_seedTerm);
            for (; (i + Vector256<float>.Count) <= x.Length; i += Vector256<float>.Count)
                GetValue(cellXVector, cellYVector, Vector256.Create(x[i..]), Vector256.Create(y[i..]), seedTerm).CopyTo(results[i..]);
        }

        for (; i < x.Length; i++)
            results[i] = GetValue(cellX, cellY, x[i], y[i]);
    }

    private static Vector256<float> GetValue(Vector256<int> cellX, Vector256<int> cellY, Vector256<float> x, Vector256<float> y, Vector256<int> seedTerm)
    {
        Vector256<float> floorX = Vector256.Floor(x);
        Vector256<float> floorY = Vector256.Floor(y);
        Vector256<int> gridX = cellX + Vector256.ConvertToInt32(floorX);
        Vector256<int> gridY = cellY + Vector256.ConvertToInt32(floorY);
        Vector256<float> tx = x - floorX;
        Vector256<float> ty = y - floorY;
        Vector256<float> sx = Fade(tx);
        Vector256<float> sy = Fade(ty);

        Vector256<int> one = Vector256<int>.One;
        Vector256<float> txLeft = tx - Vector256<float>.One;
        Vector256<float> tyUp = ty - Vector256<float>.One;
        Vector256<float> topLeft = GetCornerValue(gridX, gridY, tx, ty, seedTerm);
        Vector256<float> topRight = GetCornerValue(gridX + one, gridY, txLeft, ty, seedTerm);
        Vector256<float> bottomLeft = GetCornerValue(gridX, gridY + one, tx, tyUp, seedTerm);
        Vector256<float> bottomRight = GetCornerValue(gridX + one, gridY + one, txLeft, tyUp, seedTerm);

        Vector256<float> top = topLeft + ((topRight - topLeft) * sx);
        Vector256<float> bottom = bottomLeft + ((bottomRight - bottomLeft) * sx);
        return Vector256.Create(0.5f) + ((top + ((bottom - top) * sy)) * Vector256.Create(SPREAD));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Fade(float t) => t * t * t * ((t * ((t * 6) - 15)) + 10);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Fade(Vector256<float> t) => t * t * t * ((t * ((t * Vector256.Create(6.0f)) - Vector256.Create(15.0f))) + Vector256.Create(10.0f));

    // Distance to the corner projected on its direction (one of the 4 diagonals or the 4 axes)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float GetCornerValue(int cellX, int cellY, float x, float y)
    {
        uint hash = NoiseHash.Get(cellX, cellY, _seedTerm);
        float signY = (hash & 2) != 0 ? -1 : 1;
        if ((hash & 4) == 0)
        {
            float signX = (hash & 1) != 0 ? -1 : 1;
            return ((signX * x) + (signY * y)) * DIAGONAL;
        }

        return signY * ((hash & 1) != 0 ? y : x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> GetCornerValue(Vector256<int> cellX, Vector256<int> cellY, Vector256<float> x, Vector256<float> y, Vector256<int> seedTerm)
    {
        Vector256<uint> hash = NoiseHash.Get(cellX, cellY, seedTerm);
        Vector256<float> isBit1 = Vector256.Equals(hash & Vector256.Create(1u), Vector256.Create(1u)).AsSingle();
        Vector256<float> isBit2 = Vector256.Equals(hash & Vector256.Create(2u), Vector256.Create(2u)).AsSingle();
        Vector256<float> isDiagonal = Vector256.Equals(hash & Vector256.Create(4u), Vector256<uint>.Zero).AsSingle();

        Vector256<float> minusOne = Vector256.Create(-1.0f);
        Vector256<float> signX = Vector256.ConditionalSelect(isBit1, minusOne, Vector256<float>.One);
        Vector256<float> signY = Vector256.ConditionalSelect(isBit2, minusOne, Vector256<float>.One);

        Vector256<float> diagonal = ((signX * x) + (signY * y)) * Vector256.Create(DIAGONAL);
        Vector256<float> axis = signY * Vector256.ConditionalSelect(isBit1, y, x);
        return Vector256.ConditionalSelect(isDiagonal, diagonal, axis);
    }

    #endregion
}
