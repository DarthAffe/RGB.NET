namespace RGB.NET.Core;

/// <summary>
/// Represents something rendering colors into the devices of a <see cref="RGBSurface"/> once per frame.
/// </summary>
public interface ISurfaceRenderer
{
    /// <summary>
    /// Gets the order of this renderer.
    /// </summary>
    /// <remarks>
    /// Renderers run in ascending order, renderers with the same order in the order they were added.
    /// It is read once when the renderer is added.
    /// </remarks>
    int Order { get; }

    /// <summary>
    /// Renders the frame by writing the colors returned by <see cref="FrameContext.GetColors(IRGBDevice)"/>.
    /// </summary>
    /// <param name="context">The context of the frame.</param>
    void Render(in FrameContext context);
}
