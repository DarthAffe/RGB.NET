// ReSharper disable EventNeverSubscribedTo.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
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
    /// Gets the colors of the gradient at the specified offsets.
    /// </summary>
    /// <remarks>
    /// The default implementation calls <see cref="GetColor"/> for each offset. Gradients can override it to be faster.
    /// </remarks>
    /// <param name="offsets">The offsets to take the colors from, usually in the range [0..1].</param>
    /// <param name="results">The buffer to write the colors to, one per offset. Needs at least as many elements as <paramref name="offsets"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="results"/> is shorter than <paramref name="offsets"/>.</exception>
    void GetColors(ReadOnlySpan<float> offsets, Span<Color> results)
    {
        if (results.Length < offsets.Length) throw new ArgumentException("The results are shorter than the offsets.", nameof(results));

        for (int i = 0; i < offsets.Length; i++)
            results[i] = GetColor(offsets[i]);
    }

    /// <summary>
    /// Moves the gradient by the specified offset.
    /// </summary>
    /// <remarks>
    /// 360 units are always one complete cycle.
    /// </remarks>
    /// <param name="offset">The offset to move the gradient by.</param>
    void Move(float offset);

    /// <summary>
    /// Advances the animation of the gradient and its decorators to the specified frame.
    /// </summary>
    /// <remarks>
    /// Calls for a frame that was already advanced do nothing.
    /// Frames are counted per surface, so an instance is meant to be drawn on one surface.
    /// Shared between surfaces it is advanced by the frames of all of them and runs too fast, or skips frames if their numbers match.
    /// </remarks>
    /// <param name="time">The timing of the frame.</param>
    void Advance(in FrameTime time);
}
