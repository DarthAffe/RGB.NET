using System;
using System.Collections.Generic;
using Avalonia.Media;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// Parses the shape data of custom LEDs. It is a path in the SVG syntax, where 0 to 1 spans the size of the LED.
/// </summary>
internal static class LedShapes
{
    #region Properties & Fields

    private static readonly Dictionary<string, Geometry?> CACHE = [];

    #endregion

    #region Methods

    /// <summary>
    /// Gets the geometry of the shape data. <c>null</c> if it is not a valid path.
    /// </summary>
    public static Geometry? Get(string? data)
    {
        if (string.IsNullOrWhiteSpace(data)) return null;
        if (CACHE.TryGetValue(data, out Geometry? geometry)) return geometry;

        try
        {
            geometry = StreamGeometry.Parse(data);
        }
        catch (Exception)
        {
            // Invalid paths are shown as a problem of the LED
            geometry = null;
        }

        CACHE[data] = geometry;
        return geometry;
    }

    #endregion
}
