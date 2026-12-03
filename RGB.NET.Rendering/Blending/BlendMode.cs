namespace RGB.NET.Rendering;

/// <summary>
/// Contains a list of the ways a color is blended into the color that is already there.
/// </summary>
/// <remarks>
/// Except for <see cref="Replace"/> the alpha of the new color decides how much of the result is used.
/// </remarks>
public enum BlendMode
{
    /// <summary>
    /// The new color is drawn over the existing one (source-over).
    /// </summary>
    Normal,

    /// <summary>
    /// The new color, including its alpha, replaces the existing one.
    /// </summary>
    Replace,

    /// <summary>
    /// The channels are added, the result is clamped to 1.
    /// </summary>
    Add,

    /// <summary>
    /// The channels are multiplied.
    /// </summary>
    /// <remarks>
    /// The result is never brighter than either color.
    /// </remarks>
    Multiply,

    /// <summary>
    /// The inverted channels are multiplied.
    /// </summary>
    /// <remarks>
    /// The result is never darker than either color.
    /// </remarks>
    Screen,

    /// <summary>
    /// The brighter value of each channel is used.
    /// </summary>
    Lighten,

    /// <summary>
    /// The darker value of each channel is used.
    /// </summary>
    Darken
}
