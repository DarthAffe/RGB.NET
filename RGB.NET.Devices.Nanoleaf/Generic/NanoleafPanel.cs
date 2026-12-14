using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using RGB.NET.Core;

namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Represents a lit panel of a Nanoleaf-device, placed as it is shown in the Nanoleaf app.
/// </summary>
/// <param name="PanelId">The id of the panel, the stream addresses the panel with it.</param>
/// <param name="ShapeType">The type of the shape of the panel.</param>
/// <param name="Location">The location of the LED of the panel relative to the device.</param>
/// <param name="Size">The size of the LED of the panel.</param>
/// <param name="Shape">The shape of the LED of the panel.</param>
/// <param name="ShapeData">The outline of the panel in its LED from 0 to 1, if the shape is <see cref="Core.Shape.Custom"/>.</param>
internal readonly record struct NanoleafPanel(int PanelId, int ShapeType, Point Location, Size Size, Shape Shape, string? ShapeData)
{
    #region Constants

    // Shapes newer than the docs are shown as circles of this size
    private const double DEFAULT_SIDE_LENGTH = 100;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the lit panels of the specified layout, ordered by their id.
    /// </summary>
    /// <remarks>
    /// The layout is rotated by its global orientation and its y axis is turned to point down. The panel at the top left is at 0, 0.
    /// The units are those of the layout, a Canvas square is 100 wide.
    /// </remarks>
    /// <param name="layout">The layout reported by the device.</param>
    /// <param name="maxPanels">The highest number of panels returned.</param>
    /// <param name="litCount">The number of lit panels in the layout.</param>
    /// <returns>The first <paramref name="maxPanels"/> lit panels.</returns>
    internal static ImmutableArray<NanoleafPanel> FromLayout(NanoleafPanelLayout layout, int maxPanels, out int litCount)
    {
        double globalOrientation = layout.GlobalOrientation?.Value ?? 0;

        HashSet<int> ids = [];
        List<(NanoleafPanelPosition Position, (double X, double Y)[] Corners, double Left, double Top, double Width, double Height)> panels = [];
        foreach (NanoleafPanelPosition? position in (layout.Layout?.PositionData ?? []).OrderBy(x => x?.PanelId ?? -1))
        {
            // The stream has 2 bytes for the id
            if ((position == null) || (position.PanelId is < 0 or > ushort.MaxValue) || !ids.Add(position.PanelId)) continue;
            if (!TryGetShape(position.ShapeType, out double sideLength, out int cornerCount)) continue;

            (double x, double y) = Rotate(position.X, position.Y, globalOrientation);

            // The y axis of the layout points up, the one of RGB.NET down
            y = -y;

            if (cornerCount == 0)
            {
                panels.Add((position, [], x - (sideLength / 2), y - (sideLength / 2), sideLength, sideLength));
                continue;
            }

            (double X, double Y)[] corners = GetCorners(x, y, sideLength, cornerCount, position.Orientation + globalOrientation);
            double left = corners.Min(c => c.X);
            double top = corners.Min(c => c.Y);
            panels.Add((position, corners, left, top, corners.Max(c => c.X) - left, corners.Max(c => c.Y) - top));
        }

        litCount = panels.Count;
        if (panels.Count > maxPanels)
            panels.RemoveRange(maxPanels, panels.Count - maxPanels);

        if (panels.Count == 0) return [];

        double minX = panels.Min(p => p.Left);
        double minY = panels.Min(p => p.Top);

        ImmutableArray<NanoleafPanel>.Builder result = ImmutableArray.CreateBuilder<NanoleafPanel>(panels.Count);
        foreach ((NanoleafPanelPosition position, (double X, double Y)[] corners, double left, double top, double width, double height) in panels)
            result.Add(new NanoleafPanel(position.PanelId, position.ShapeType,
                                         new Point(Round(left - minX), Round(top - minY)), new Size(Round(width), Round(height)),
                                         corners.Length == 0 ? Shape.Circle : Shape.Custom,
                                         corners.Length == 0 ? null : GetShapeData(corners, left, top, width, height)));

        return result.MoveToImmutable();
    }

    /// <summary>
    /// Gets the side length and the number of corners of the specified shape, as listed in the Open API.
    /// </summary>
    /// <param name="shapeType">The type of the shape.</param>
    /// <param name="sideLength">The side length in the units of the layout.</param>
    /// <param name="cornerCount">The number of corners, 0 for shapes that are no regular polygon.</param>
    /// <returns><c>true</c> if the shape is lit; otherwise, <c>false</c>.</returns>
    internal static bool TryGetShape(int shapeType, out double sideLength, out int cornerCount)
    {
        bool isLit;
        (isLit, sideLength, cornerCount) = shapeType switch
        {
            0 => (true, 150, 3), // Triangle (Light Panels)
            2 or 3 or 4 => (true, 100, 4), // Square, Control Square Master and Passive (Canvas)
            7 => (true, 67, 6), // Hexagon (Shapes)
            8 => (true, 134, 3), // Triangle (Shapes)
            9 => (true, 67, 3), // Mini Triangle (Shapes)
            14 => (true, 134, 6), // Elements Hexagon
            15 => (true, 58, 0), // Elements Hexagon Corner
            17 => (true, 154, 0), // Light Lines
            18 => (true, 77, 0), // Light Lines Single Zone
            29 => (true, 50, 0), // 4D Lightstrip
            30 or 31 or 32 => (true, 180, 4), // Skylight Panel, Skylight Controller Primary and Passive

            // Rhythm, Shapes Controller, Lines Connector, Controller Cap and Power Connector have no LEDs
            1 or 12 or 16 or 19 or 20 => (false, 0, 0),

            _ => (true, DEFAULT_SIDE_LENGTH, 0)
        };

        return isLit;
    }

    // The orientations are measured counter clockwise, with the y axis pointing up
    private static (double X, double Y) Rotate(double x, double y, double degrees)
    {
        double radians = (degrees * Math.PI) / 180;
        (double sin, double cos) = Math.SinCos(radians);
        return ((x * cos) - (y * sin), (x * sin) + (y * cos));
    }

    // At orientation 0 triangles point up and squares and hexagons have a flat top
    private static (double X, double Y)[] GetCorners(double x, double y, double sideLength, int cornerCount, double orientation)
    {
        double radius = sideLength / (2 * Math.Sin(Math.PI / cornerCount));
        double start = cornerCount switch
        {
            3 => 90,
            4 => 45,
            _ => 0
        };

        (double X, double Y)[] corners = new (double X, double Y)[cornerCount];
        for (int i = 0; i < cornerCount; i++)
        {
            double radians = ((start + orientation + ((360.0 * i) / cornerCount)) * Math.PI) / 180;
            (double sin, double cos) = Math.SinCos(radians);

            // The y axis is already turned to point down
            corners[i] = (x + (radius * cos), y - (radius * sin));
        }

        return corners;
    }

    private static string GetShapeData((double X, double Y)[] corners, double left, double top, double width, double height)
    {
        StringBuilder data = new();
        for (int i = 0; i < corners.Length; i++)
        {
            data.Append(i == 0 ? "M " : " L ");
            data.Append(Format((corners[i].X - left) / width)).Append(',').Append(Format((corners[i].Y - top) / height));
        }

        return data.Append(" Z").ToString();
    }

    private static string Format(double value)
    {
        double rounded = Math.Round(value, 4);

        // Not "-0" for corners a rounding error put a little left of the box
        return (rounded == 0 ? 0 : rounded).ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static float Round(double value)
    {
        double rounded = Math.Round(value, 2);
        return rounded == 0 ? 0 : (float)rounded;
    }

    #endregion
}
