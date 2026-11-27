// ReSharper disable MemberCanBePrivate.Global

using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents the information a <see cref="IBrush"/> is rendered with.
/// </summary>
public readonly struct BrushContext
{
    #region Properties & Fields

    /// <summary>
    /// Gets the area the brush is rendered in.
    /// That's the bounds of the rendered LEDs moved to the origin for <see cref="RenderMode.Relative"/> and the bounds of the surface for <see cref="RenderMode.Absolute"/>.
    /// </summary>
    public Rectangle Area { get; }

    /// <summary>
    /// Gets the timing of the rendered frame.
    /// </summary>
    public FrameTime Time { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BrushContext"/> struct.
    /// </summary>
    /// <param name="area">The area the brush is rendered in.</param>
    /// <param name="time">The timing of the rendered frame.</param>
    public BrushContext(Rectangle area, FrameTime time)
    {
        this.Area = area;
        this.Time = time;
    }

    #endregion
}
