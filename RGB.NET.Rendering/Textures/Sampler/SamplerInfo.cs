using System;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents a region of pixels to sample.
/// </summary>
/// <typeparam name="T">The type of the pixels.</typeparam>
public readonly ref struct SamplerInfo<T>
{
    #region Properties & Fields

    private readonly ReadOnlySpan<T> _data;
    private readonly int _x;
    private readonly int _y;
    private readonly int _stride;

    /// <summary>
    /// Gets the width of the region in pixels.
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// Gets the height of the region in pixels.
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// Gets the pixels of the specified row of the region.
    /// </summary>
    /// <param name="row">The row, from 0 to <see cref="Height"/> - 1.</param>
    /// <returns>The <see cref="Width"/> pixels of the row.</returns>
    public ReadOnlySpan<T> this[int row] => _data.Slice(((_y + row) * _stride) + _x, Width);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SamplerInfo{T}" /> struct.
    /// </summary>
    /// <param name="x">The x-location of the region in pixels.</param>
    /// <param name="y">The y-location of the region in pixels.</param>
    /// <param name="width">The width of the region in pixels.</param>
    /// <param name="height">The height of the region in pixels.</param>
    /// <param name="stride">The distance between the starts of two rows of the data, in pixels.</param>
    /// <param name="data">The pixels the region is taken from.</param>
    public SamplerInfo(int x, int y, int width, int height, int stride, ReadOnlySpan<T> data)
    {
        this._x = x;
        this._y = y;
        this._stride = stride;
        this._data = data;
        this.Width = width;
        this.Height = height;
    }

    #endregion
}
