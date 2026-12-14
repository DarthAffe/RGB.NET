// ReSharper disable UnusedMember.Global

namespace RGB.NET.Rendering;

/// <summary>
/// Contains a list of the areas a <see cref="IBrush"/> can be rendered in.
/// </summary>
public enum RenderMode
{
    /// <summary>
    /// The brush is rendered in the bounds of the LEDs it is rendered for, moved to the origin.
    /// </summary>
    Relative,

    /// <summary>
    /// The brush is rendered in the bounds of the whole surface.
    /// </summary>
    Absolute
}
