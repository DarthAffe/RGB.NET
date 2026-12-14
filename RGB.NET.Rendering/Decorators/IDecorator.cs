using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents a basic decorator.
/// </summary>
public interface IDecorator
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether the decorator is enabled and applied.
    /// </summary>
    bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the order in which decorators of the same object are applied.
    /// </summary>
    /// <remarks>
    /// Lower orders are applied first, decorators with the same order in the order they were added.
    /// </remarks>
    int Order { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Advances the animation of the decorator to the specified frame.
    /// </summary>
    /// <remarks>
    /// It is called by the decorated object once per frame, before the decorator is applied.
    /// Frames are counted per surface, so an instance is meant to be drawn on one surface.
    /// Shared between surfaces it is advanced by the frames of all of them and runs too fast, or skips frames if their numbers match.
    /// </remarks>
    /// <param name="time">The timing of the frame.</param>
    void Advance(in FrameTime time);

    /// <summary>
    /// Called when the decorator was added to the specified object.
    /// </summary>
    /// <param name="decoratable">The object the decorator was added to.</param>
    void OnAttached(IDecoratable decoratable);

    /// <summary>
    /// Called when the decorator was removed from the specified object.
    /// </summary>
    /// <param name="decoratable">The object the decorator was removed from.</param>
    void OnDetached(IDecoratable decoratable);

    #endregion
}
