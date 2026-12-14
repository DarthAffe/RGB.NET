// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a texture made of pixels (like a common image).
/// </summary>
/// <remarks>
/// Use <see cref="ImageTexture"/> for pixels in one of the HPPH color formats.
/// </remarks>
/// <typeparam name="T">The type of the pixels.</typeparam>
public abstract class PixelTexture<T> : AbstractBindable, ITexture
    where T : unmanaged
{
    #region Properties & Fields

    private readonly int _width;
    private readonly int _height;

    /// <summary>
    /// Gets the pixels, row after row.
    /// </summary>
    protected abstract ReadOnlySpan<T> Data { get; }

    /// <summary>
    /// Gets the distance between the starts of two rows, in pixels.
    /// </summary>
    protected int Stride { get; }

    /// <summary>
    /// Gets or sets the sampler used to get the color of an area covering more than one pixel.
    /// </summary>
    public ISampler<T> Sampler
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            SetProperty(ref field, value);
        }
    }

    /// <summary>
    /// Gets the size of the texture in pixels.
    /// </summary>
    public Size Size { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PixelTexture{T}" /> class.
    /// </summary>
    /// <param name="width">The width of the texture.</param>
    /// <param name="height">The height of the texture.</param>
    /// <param name="sampler">The sampler used to get the color of an area covering more than one pixel.</param>
    /// <param name="stride">The distance between the starts of two rows in pixels, or -1 if it is the width.</param>
    protected PixelTexture(int width, int height, ISampler<T> sampler, int stride = -1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        if (stride == -1) stride = width;
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, width);

        this._width = width;
        this._height = height;
        this.Stride = stride;
        this.Sampler = sampler;

        Size = new Size(width, height);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public Color Sample(in Rectangle normalizedArea)
    {
        ReadOnlySpan<T> data = Data;
        return IsEmpty(data) ? Color.Transparent : Sample(data, normalizedArea);
    }

    /// <inheritdoc />
    public void Sample(ReadOnlySpan<Rectangle> normalizedAreas, Span<Color> results)
    {
        if (results.Length < normalizedAreas.Length) throw new ArgumentException("The results are shorter than the areas.", nameof(results));

        ReadOnlySpan<T> data = Data;
        if (IsEmpty(data))
        {
            results[..normalizedAreas.Length].Fill(Color.Transparent);
            return;
        }

        for (int i = 0; i < normalizedAreas.Length; i++)
            results[i] = Sample(data, normalizedAreas[i]);
    }

    private bool IsEmpty(ReadOnlySpan<T> data) => (data.Length == 0) || (_width == 0) || (_height == 0);

    private Color Sample(ReadOnlySpan<T> data, in Rectangle normalizedArea)
    {
        (int x, int y, int width, int height) = TextureRegion.Get(normalizedArea, _width, _height);
        T pixel = (width == 1) && (height == 1)
                      ? data[(y * Stride) + x]
                      : Sampler.Sample(new SamplerInfo<T>(x, y, width, height, Stride, data));

        return GetColor(pixel);
    }

    /// <summary>
    /// Converts a pixel to a color.
    /// </summary>
    /// <param name="pixel">The pixel.</param>
    /// <returns>The color of the pixel.</returns>
    protected abstract Color GetColor(T pixel);

    /// <summary>
    /// Throws if the data is too short for the size and the stride of this texture.
    /// </summary>
    /// <param name="dataLength">The number of pixels of the data.</param>
    /// <exception cref="ArgumentException">The data is too short.</exception>
    protected void ValidateDataLength(int dataLength)
    {
        int required = _height == 0 ? 0 : (((_height - 1) * Stride) + _width);
        if (dataLength < required) throw new ArgumentException($"The data has {dataLength} pixels, but a {_width}x{_height} texture with a stride of {Stride} needs {required}.");
    }

    #endregion
}

/// <inheritdoc />
/// <summary>
/// Represents a texture made of color pixels.
/// </summary>
public sealed class PixelTexture : PixelTexture<Color>
{
    #region Properties & Fields

    private readonly Color[] _data;
    /// <inheritdoc />
    protected override ReadOnlySpan<Color> Data => _data;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PixelTexture" /> class.
    /// A <see cref="AverageColorSampler"/> is used.
    /// </summary>
    /// <param name="width">The width of the texture.</param>
    /// <param name="height">The height of the texture.</param>
    /// <param name="data">The pixels of the texture, row after row.</param>
    public PixelTexture(int width, int height, Color[] data)
        : this(width, height, data, new AverageColorSampler())
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="PixelTexture" /> class.
    /// </summary>
    /// <param name="width">The width of the texture.</param>
    /// <param name="height">The height of the texture.</param>
    /// <param name="data">The pixels of the texture, row after row.</param>
    /// <param name="sampler">The sampler used to get the color of an area covering more than one pixel.</param>
    /// <exception cref="ArgumentException"><paramref name="data"/> is too short for the size.</exception>
    public PixelTexture(int width, int height, Color[] data, ISampler<Color> sampler)
        : base(width, height, sampler)
    {
        ArgumentNullException.ThrowIfNull(data);
        ValidateDataLength(data.Length);

        this._data = data;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override Color GetColor(Color pixel) => pixel;

    #endregion
}
