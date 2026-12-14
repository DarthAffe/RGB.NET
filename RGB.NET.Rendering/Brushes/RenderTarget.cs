// ReSharper disable MemberCanBePrivate.Global

using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents a single LED a <see cref="IBrush"/> is rendered for.
/// </summary>
public readonly struct RenderTarget
{
    #region Properties & Fields

    /// <summary>
    /// Gets the LED this target belongs to.
    /// </summary>
    public Led Led { get; }

    /// <summary>
    /// Gets the area of the LED in the space of <see cref="BrushContext.Area"/>.
    /// </summary>
    public Rectangle Rectangle { get; }

    /// <summary>
    /// Gets the center of <see cref="Rectangle"/>.
    /// </summary>
    public Point Center => Rectangle.Center;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RenderTarget"/> struct.
    /// </summary>
    /// <param name="led">The LED this target belongs to.</param>
    /// <param name="rectangle">The area of the LED in the space of <see cref="BrushContext.Area"/>.</param>
    public RenderTarget(Led led, Rectangle rectangle)
    {
        this.Led = led;
        this.Rectangle = rectangle;
    }

    #endregion
}
