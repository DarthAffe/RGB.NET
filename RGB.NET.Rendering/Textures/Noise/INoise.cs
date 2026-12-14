using System;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents a source of 2D noise drawn by a <see cref="NoiseTexture"/>.
/// </summary>
/// <remarks>
/// Locations one unit apart are about one noise cell apart. The values average 0.5 and stay mostly in the range [0..1].
/// A location is given as a cell and a position relative to it, (cellX + x, cellY + y), so the noise keeps its precision far away from the origin.
/// The noise is only called on the frame thread.
/// </remarks>
public interface INoise
{
    /// <summary>
    /// Gets the noise at the specified location.
    /// </summary>
    /// <param name="cellX">The x-coordinate of the cell the location is relative to.</param>
    /// <param name="cellY">The y-coordinate of the cell the location is relative to.</param>
    /// <param name="x">The x-coordinate of the location, relative to the cell.</param>
    /// <param name="y">The y-coordinate of the location, relative to the cell.</param>
    /// <returns>The noise at the location.</returns>
    float GetValue(int cellX, int cellY, float x, float y);

    /// <summary>
    /// Gets the noise at the specified locations.
    /// </summary>
    /// <remarks>
    /// The default implementation calls <see cref="GetValue"/> for each location. Noises can override it to be faster.
    /// </remarks>
    /// <param name="cellX">The x-coordinate of the cell all locations are relative to.</param>
    /// <param name="cellY">The y-coordinate of the cell all locations are relative to.</param>
    /// <param name="x">The x-coordinates of the locations, relative to the cell.</param>
    /// <param name="y">The y-coordinates of the locations, relative to the cell, one per x-coordinate.</param>
    /// <param name="results">The buffer to write the noise to, one per location.</param>
    /// <exception cref="ArgumentException"><paramref name="y"/> or <paramref name="results"/> is shorter than <paramref name="x"/>.</exception>
    void GetValues(int cellX, int cellY, ReadOnlySpan<float> x, ReadOnlySpan<float> y, Span<float> results)
    {
        NoiseHash.ThrowIfTooShort(x, y, results);

        for (int i = 0; i < x.Length; i++)
            results[i] = GetValue(cellX, cellY, x[i], y[i]);
    }
}
