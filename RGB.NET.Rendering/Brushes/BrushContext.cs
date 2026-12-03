// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents the information a <see cref="IBrush"/> is rendered with.
/// </summary>
/// <remarks>
/// It is only valid during the call it is passed to.
/// </remarks>
public readonly ref struct BrushContext
{
    #region Properties & Fields

    /// <summary>
    /// Gets the area the brush is rendered in.
    /// </summary>
    /// <remarks>
    /// That is the bounds of the rendered LEDs moved to the origin for <see cref="RenderMode.Relative"/> and the bounds of the surface for <see cref="RenderMode.Absolute"/>.
    /// </remarks>
    public Rectangle Area { get; }

    /// <summary>
    /// Gets the timing of the rendered frame.
    /// </summary>
    public FrameTime Time { get; }

    /// <summary>
    /// Gets the <see cref="RenderTarget.Rectangle"/> of every target normalized to the <see cref="Area"/>, in the order of the targets.
    /// </summary>
    /// <remarks>
    /// (0, 0, 1, 1) is the whole area.
    /// It is empty if the caller does not provide them. Brushes that need them calculate them with <see cref="Rectangle.NormalizeTo"/> then.
    /// </remarks>
    public ReadOnlySpan<Rectangle> NormalizedRectangles { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BrushContext"/> struct without normalized rectangles.
    /// </summary>
    /// <param name="area">The area the brush is rendered in.</param>
    /// <param name="time">The timing of the rendered frame.</param>
    public BrushContext(Rectangle area, FrameTime time)
        : this(area, time, [])
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="BrushContext"/> struct.
    /// </summary>
    /// <param name="area">The area the brush is rendered in.</param>
    /// <param name="time">The timing of the rendered frame.</param>
    /// <param name="normalizedRectangles">The rectangle of every target normalized to the area, in the order of the targets.</param>
    public BrushContext(Rectangle area, FrameTime time, ReadOnlySpan<Rectangle> normalizedRectangles)
    {
        this.Area = area;
        this.Time = time;
        this.NormalizedRectangles = normalizedRectangles;
    }

    #endregion
}
