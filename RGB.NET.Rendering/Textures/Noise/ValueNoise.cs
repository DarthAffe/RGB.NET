// ReSharper disable MemberCanBePrivate.Global

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents value noise: a random value at every grid point, smoothly interpolated in between.
/// </summary>
/// <remarks>
/// It forms soft blobs that line up with the axes.
/// </remarks>
public sealed class ValueNoise : INoise
{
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
    /// Initializes a new instance of the <see cref="ValueNoise"/> class.
    /// </summary>
    /// <param name="seed">The seed of the noise.</param>
    public ValueNoise(int seed = 0)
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
        float sx = tx * tx * (3 - (2 * tx));
        float sy = ty * ty * (3 - (2 * ty));

        float topLeft = GetCornerValue(gridX, gridY);
        float topRight = GetCornerValue(gridX + 1, gridY);
        float bottomLeft = GetCornerValue(gridX, gridY + 1);
        float bottomRight = GetCornerValue(gridX + 1, gridY + 1);

        float top = topLeft + ((topRight - topLeft) * sx);
        float bottom = bottomLeft + ((bottomRight - bottomLeft) * sx);
        return top + ((bottom - top) * sy);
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
        Vector256<float> sx = tx * tx * (Vector256.Create(3.0f) - (Vector256.Create(2.0f) * tx));
        Vector256<float> sy = ty * ty * (Vector256.Create(3.0f) - (Vector256.Create(2.0f) * ty));

        Vector256<int> one = Vector256<int>.One;
        Vector256<float> topLeft = GetCornerValue(gridX, gridY, seedTerm);
        Vector256<float> topRight = GetCornerValue(gridX + one, gridY, seedTerm);
        Vector256<float> bottomLeft = GetCornerValue(gridX, gridY + one, seedTerm);
        Vector256<float> bottomRight = GetCornerValue(gridX + one, gridY + one, seedTerm);

        Vector256<float> top = topLeft + ((topRight - topLeft) * sx);
        Vector256<float> bottom = bottomLeft + ((bottomRight - bottomLeft) * sx);
        return top + ((bottom - top) * sy);
    }

    // Lower 24 bits of the hash as [0..1)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float GetCornerValue(int x, int y) => (NoiseHash.Get(x, y, _seedTerm) & 0xFFFFFF) * (1.0f / 16777216.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> GetCornerValue(Vector256<int> x, Vector256<int> y, Vector256<int> seedTerm)
        => Vector256.ConvertToSingle((NoiseHash.Get(x, y, seedTerm) & Vector256.Create(0xFFFFFFu)).AsInt32()) * Vector256.Create(1.0f / 16777216.0f);

    #endregion
}
