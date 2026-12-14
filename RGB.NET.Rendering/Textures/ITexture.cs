using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Represents a basic texture.
/// </summary>
/// <remarks>
/// Areas are normalized: (0, 0, 1, 1) is the whole texture.
/// </remarks>
public interface ITexture
{
    /// <summary>
    /// Advances the animation of the texture to the specified frame.
    /// </summary>
    /// <remarks>
    /// Frames are counted per surface, so an instance is meant to be drawn on one surface.
    /// Shared between surfaces it is advanced by the frames of all of them and runs too fast, or skips frames if their numbers match.
    /// </remarks>
    /// <param name="time">The timing of the frame.</param>
    void Advance(in FrameTime time) { }

    /// <summary>
    /// Gets the sampled color of the specified area.
    /// </summary>
    /// <param name="normalizedArea">The area to sample, normalized to the size of the texture.</param>
    /// <returns>The sampled color.</returns>
    Color Sample(in Rectangle normalizedArea);

    /// <summary>
    /// Gets the sampled colors of the specified areas.
    /// </summary>
    /// <remarks>
    /// The default implementation calls <see cref="Sample(in Rectangle)"/> for each area. Textures can override it to sample faster.
    /// </remarks>
    /// <param name="normalizedAreas">The areas to sample, normalized to the size of the texture.</param>
    /// <param name="results">The buffer to write the colors to, one per area. Needs at least as many elements as <paramref name="normalizedAreas"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="results"/> is shorter than <paramref name="normalizedAreas"/>.</exception>
    void Sample(ReadOnlySpan<Rectangle> normalizedAreas, Span<Color> results)
    {
        if (results.Length < normalizedAreas.Length) throw new ArgumentException("The results are shorter than the areas.", nameof(results));

        for (int i = 0; i < normalizedAreas.Length; i++)
            results[i] = Sample(normalizedAreas[i]);
    }
}
