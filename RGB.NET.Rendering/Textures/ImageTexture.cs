// ReSharper disable MemberCanBePrivate.Global

using System;
using HPPH;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a texture drawing an <see cref="IImage"/>.
/// </summary>
/// <remarks>
/// Every HPPH color format works, for example <see cref="ColorRGB"/> or <see cref="ColorBGRA"/>.
/// Raw pixel data can be drawn without copying it by wrapping it with <see cref="Image{T}.Wrap"/>.
/// </remarks>
public sealed class ImageTexture : AbstractBindable, ITexture
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the image drawn by this texture.
    /// </summary>
    public IImage Image
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            // Compared by reference, a new frame of a capture is a new image anyway
            IImage? oldImage = field;
            if (ReferenceEquals(oldImage, value)) return;

            field = value;
            OnPropertyChanged();
            if ((oldImage?.Width != value.Width) || (oldImage.Height != value.Height))
                OnPropertyChanged(nameof(Size));
        }
    }

    /// <summary>
    /// Gets the size of the texture in pixels.
    /// </summary>
    public Size Size
    {
        get
        {
            IImage image = Image;
            return new Size(image.Width, image.Height);
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ImageTexture" /> class.
    /// </summary>
    /// <param name="image">The image drawn by this texture.</param>
    public ImageTexture(IImage image)
    {
        this.Image = image;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// The pixels of the area are averaged.
    /// </remarks>
    public Color Sample(in Rectangle normalizedArea)
    {
        IImage image = Image;
        if ((image.Width == 0) || (image.Height == 0)) return Color.Transparent;

        (int x, int y, int width, int height) = TextureRegion.Get(normalizedArea, image.Width, image.Height);
        return image.Execute<AverageOperation, Color>(new AverageOperation(x, y, width, height));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The pixels of each area are averaged. <see cref="Image"/> is read once, so all areas are sampled from the same image.
    /// </remarks>
    public void Sample(ReadOnlySpan<Rectangle> normalizedAreas, Span<Color> results)
    {
        if (results.Length < normalizedAreas.Length) throw new ArgumentException("The results are shorter than the areas.", nameof(results));

        IImage image = Image;
        if ((image.Width == 0) || (image.Height == 0))
        {
            results[..normalizedAreas.Length].Fill(Color.Transparent);
            return;
        }

        image.Execute<AverageAllOperation, int>(new AverageAllOperation(normalizedAreas, results));
    }

    #endregion

    private readonly struct AverageOperation(int x, int y, int width, int height) : IImageOperation<Color>
    {
        public Color Execute<T>(RefImage<T> image)
            where T : unmanaged, IColor<T>
            => Color.FromColor(image[x, y, width, height].Average());
    }

    private readonly ref struct AverageAllOperation(ReadOnlySpan<Rectangle> normalizedAreas, Span<Color> results) : IImageOperation<int>
    {
        private readonly ReadOnlySpan<Rectangle> _normalizedAreas = normalizedAreas;
        private readonly Span<Color> _results = results;

        public int Execute<T>(RefImage<T> image)
            where T : unmanaged, IColor<T>
        {
            for (int i = 0; i < _normalizedAreas.Length; i++)
            {
                (int x, int y, int width, int height) = TextureRegion.Get(_normalizedAreas[i], image.Width, image.Height);
                _results[i] = Color.FromColor(image[x, y, width, height].Average());
            }

            return _normalizedAreas.Length;
        }
    }
}
