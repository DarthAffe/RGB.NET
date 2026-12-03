using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Maps normalized areas to pixel regions.
/// </summary>
internal static class TextureRegion
{
    #region Methods

    /// <summary>
    /// Gets the pixel region of a normalized area.
    /// </summary>
    /// <remarks>
    /// It is clamped to the texture and covers at least one pixel.
    /// </remarks>
    public static (int x, int y, int width, int height) Get(in Rectangle normalizedArea, int textureWidth, int textureHeight)
    {
        (int x, int width) = Get(normalizedArea.Location.X, normalizedArea.Size.Width, textureWidth);
        (int y, int height) = Get(normalizedArea.Location.Y, normalizedArea.Size.Height, textureHeight);
        return (x, y, width, height);
    }

    private static (int start, int length) Get(float location, float size, int textureSize)
    {
        int start = Math.Clamp((int)MathF.Round(location * textureSize), 0, textureSize - 1);
        int end = Math.Clamp((int)MathF.Round((location + size) * textureSize), start + 1, textureSize);
        return (start, end - start);
    }

    #endregion
}
