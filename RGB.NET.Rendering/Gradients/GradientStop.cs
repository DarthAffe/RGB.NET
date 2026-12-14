// ReSharper disable MemberCanBePrivate.Global

using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a stop on a <see cref="LinearGradient"/>.
/// </summary>
public sealed class GradientStop : AbstractBindable
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the offset of this stop.
    /// </summary>
    /// <remarks>
    /// It is usually in the range [0..1], but does not need to be.
    /// </remarks>
    public float Offset
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets the color of this stop.
    /// </summary>
    public Color Color
    {
        get;
        set => SetProperty(ref field, value);
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="GradientStop"/> class.
    /// </summary>
    /// <param name="offset">The offset of this stop.</param>
    /// <param name="color">The color of this stop.</param>
    public GradientStop(float offset, Color color)
    {
        this.Offset = offset;
        this.Color = color;
    }

    #endregion
}
