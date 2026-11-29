// ReSharper disable EventNeverSubscribedTo.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents a basic gradient.
/// </summary>
public interface IGradient : IDecoratable<IGradientDecorator>
{
    /// <summary>
    /// Occurs when the colors of the gradient changed.
    /// </summary>
    event EventHandler? GradientChanged;

    /// <summary>
    /// Gets the color of the gradient at the specified offset.
    /// </summary>
    /// <param name="offset">The offset to take the color from, usually in the range [0..1].</param>
    /// <returns>The color at the offset.</returns>
    Color GetColor(float offset);

    /// <summary>
    /// Moves the gradient by the specified offset. 360 units are always one complete cycle.
    /// </summary>
    /// <param name="offset">The offset to move the gradient by.</param>
    void Move(float offset);

    /// <summary>
    /// Advances the animation of the gradient and its decorators to the specified frame.
    /// Calls for a frame that was already advanced do nothing.
    /// </summary>
    /// <remarks>
    /// Frames are counted per surface, so an instance is meant to be drawn on one surface.
    /// Shared between surfaces it's advanced by the frames of all of them and runs too fast, or skips frames if their numbers match.
    /// </remarks>
    /// <param name="time">The timing of the frame.</param>
    void Advance(in FrameTime time);
}
