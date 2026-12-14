// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using RGB.NET.Layout.Authoring.Shapes;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents the path of a custom shape, in the SVG path syntax where 0 to 1 spans the size of the LED or device.
/// </summary>
/// <remarks>
/// Curves and arcs are flattened into lines, which is precise enough to find overlapping LEDs. <see cref="ShapeOutline"/> keeps the curves.
/// </remarks>
public sealed class ShapePath
{
    #region Constants

    // Lines of a flattened curve
    private const int CURVE_SEGMENTS = 16;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the closed figures of the path as points.
    /// </summary>
    public ImmutableArray<ImmutableArray<(double X, double Y)>> Figures { get; }

    #endregion

    #region Constructors

    private ShapePath(ImmutableArray<ImmutableArray<(double X, double Y)>> figures)
    {
        this.Figures = figures;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Tries to parse the specified path data.
    /// </summary>
    /// <param name="data">The path data, like "M0,0 L1,0 L1,1 Z".</param>
    /// <param name="path">The path if the data is valid; otherwise <c>null</c>.</param>
    /// <param name="error">What is wrong with the data if it is invalid; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if the data is a valid path; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string data, [NotNullWhen(true)] out ShapePath? path, [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(data);

        path = null;
        if (!ShapeOutline.TryParse(data, out ShapeOutline? outline, out error)) return false;

        path = new ShapePath([.. outline.Flatten(CURVE_SEGMENTS).Select(figure => figure.Select(point => (point.X, point.Y)).ToImmutableArray())]);
        return true;
    }

    /// <summary>
    /// Checks if the specified point is inside the path, using the even-odd rule.
    /// </summary>
    /// <param name="x">The x-coordinate, 0 to 1 spans the width.</param>
    /// <param name="y">The y-coordinate, 0 to 1 spans the height.</param>
    /// <returns><c>true</c> if the point is inside; otherwise, <c>false</c>.</returns>
    public bool Contains(double x, double y)
    {
        bool inside = false;
        foreach (ImmutableArray<(double X, double Y)> figure in Figures)
            for (int i = 0, j = figure.Length - 1; i < figure.Length; j = i++)
            {
                (double x1, double y1) = figure[i];
                (double x2, double y2) = figure[j];
                if (((y1 > y) != (y2 > y)) && (x < (((x2 - x1) * (y - y1)) / (y2 - y1)) + x1))
                    inside = !inside;
            }

        return inside;
    }

    #endregion
}
