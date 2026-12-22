using System;

namespace RGB.NET.Core;

/// <summary>
/// Offers some extensions and helper-methods for the work with rectangles.
/// </summary>
public static class RectangleExtensions
{
    #region Methods

    /// <summary>
    /// Calculates the percentage of intersection of a rectangle.
    /// </summary>
    /// <param name="rect">The rectangle to calculate the intersection for.</param>
    /// <param name="intersectingRect">The intersecting rectangle.</param>
    /// <returns>The percentage of intersection, from 0 to 1. Exactly 1 if the rectangle is completely covered.</returns>
    public static float CalculateIntersectPercentage(this Rectangle rect, Rectangle intersectingRect)
    {
        if (rect.IsEmpty || intersectingRect.IsEmpty) return 0;

        // The rounding of the calculation can end up slightly below or above 1
        if (intersectingRect.Contains(rect)) return 1;

        Rectangle intersection = rect.CalculateIntersection(intersectingRect);
        return Math.Min(1, (intersection.Size.Width * intersection.Size.Height) / (rect.Size.Width * rect.Size.Height));
    }

    /// <summary>
    /// Calculates the <see cref="Rectangle"/> representing the intersection of this <see cref="Rectangle"/> and the one provided as parameter.
    /// </summary>
    /// <param name="rect">The rectangle to calculate the intersection for.</param>
    /// <param name="intersectingRectangle">The intersecting <see cref="Rectangle"/>.</param>
    /// <returns>A new <see cref="Rectangle"/> representing the intersection this <see cref="Rectangle"/> and the one provided as parameter.</returns>
    public static Rectangle CalculateIntersection(this Rectangle rect, Rectangle intersectingRectangle)
    {
        float x1 = Math.Max(rect.Location.X, intersectingRectangle.Location.X);
        float x2 = Math.Min(rect.Location.X + rect.Size.Width, intersectingRectangle.Location.X + intersectingRectangle.Size.Width);

        float y1 = Math.Max(rect.Location.Y, intersectingRectangle.Location.Y);
        float y2 = Math.Min(rect.Location.Y + rect.Size.Height, intersectingRectangle.Location.Y + intersectingRectangle.Size.Height);

        if ((x2 >= x1) && (y2 >= y1))
            return new Rectangle(x1, y1, x2 - x1, y2 - y1);

        return new Rectangle();
    }

    /// <summary>
    /// Determines whether the specified <see cref="Point"/> is contained within this <see cref="Rectangle"/>.
    /// </summary>
    /// <param name="rect">The containing rectangle.</param>
    /// <param name="point">The <see cref="Point"/> to test.</param>
    /// <returns><c>true</c> if the rectangle contains the specified point; otherwise <c>false</c>.</returns>
    public static bool Contains(this Rectangle rect, Point point) => rect.Contains(point.X, point.Y);

    /// <summary>
    /// Determines whether the specified location is contained within this <see cref="Rectangle"/>.
    /// </summary>
    /// <param name="rect">The containing rectangle.</param>
    /// <param name="x">The X-location to test.</param>
    /// <param name="y">The Y-location to test.</param>
    /// <returns><c>true</c> if the rectangle contains the specified coordinates; otherwise <c>false</c>.</returns>
    public static bool Contains(this Rectangle rect, float x, float y) => (rect.Location.X <= x) && (x < (rect.Location.X + rect.Size.Width))
                                                                          && (rect.Location.Y <= y) && (y < (rect.Location.Y + rect.Size.Height));

    /// <summary>
    /// Determines whether the specified <see cref="Rectangle"/> is contained within this <see cref="Rectangle"/>.
    /// </summary>
    /// <param name="rect">The containing rectangle.</param>
    /// <param name="rect2">The <see cref="Rectangle"/> to test.</param>
    /// <returns><c>true</c> if the rectangle contains the specified rect; otherwise <c>false</c>.</returns>
    public static bool Contains(this Rectangle rect, Rectangle rect2) => (rect.Location.X <= rect2.Location.X) && ((rect2.Location.X + rect2.Size.Width) <= (rect.Location.X + rect.Size.Width))
                                                                            && (rect.Location.Y <= rect2.Location.Y) && ((rect2.Location.Y + rect2.Size.Height) <= (rect.Location.Y + rect.Size.Height));

    /// <summary>
    /// Moves the specified <see cref="Rectangle"/> by the specified amount.
    /// </summary>
    /// <param name="rect">The <see cref="Rectangle"/> to move.</param>
    /// <param name="point">The amount to move.</param>
    /// <returns>The moved rectangle.</returns>
    public static Rectangle Translate(this Rectangle rect, Point point) => rect.Translate(point.X, point.Y);

    /// <summary>
    /// Moves the specified <see cref="Rectangle"/> by the specified amount.
    /// </summary>
    /// <param name="rect">The <see cref="Rectangle"/> to move.</param>
    /// <param name="x">The x-ammount to move.</param>
    /// <param name="y">The y-ammount to move.</param>
    /// <returns>The moved rectangle.</returns>
    public static Rectangle Translate(this Rectangle rect, float x = 0, float y = 0) => new(rect.Location.Translate(x, y), rect.Size);

    /// <summary>
    /// Rotates the specified <see cref="Rectangle"/> by the specified amuont around the specified origin.
    /// </summary>
    /// <remarks>
    /// The returned array of <see cref="Point"/> is filled with the new locations of the rectangle clockwise starting from the top left:
    /// [0] = top left
    /// [1] = top right
    /// [2] = bottom right
    /// [3] = bottom left
    /// </remarks>
    /// <param name="rect">The <see cref="Rectangle"/> to rotate.</param>
    /// <param name="rotation">The rotation.</param>
    /// <param name="origin">The origin to rotate around. [0,0] if not set.</param>
    /// <returns>A array of <see cref="Point"/> containing the new locations of the corners of the original rectangle.</returns>
    public static Point[] Rotate(this Rectangle rect, Rotation rotation, Point origin = new())
    {
        Point[] points =
        [
            rect.Location, // top left
            new(rect.Location.X + rect.Size.Width, rect.Location.Y), // top right
            new(rect.Location.X + rect.Size.Width, rect.Location.Y + rect.Size.Height), // bottom right
            new(rect.Location.X, rect.Location.Y + rect.Size.Height), // bottom left
        ];

        float sin = MathF.Sin(rotation.Radians);
        float cos = MathF.Cos(rotation.Radians);

        for (int i = 0; i < points.Length; i++)
        {
            Point point = points[i];
            point = new Point(point.X - origin.X, point.Y - origin.Y);
            point = new Point((point.X * cos) - (point.Y * sin), (point.X * sin) + (point.Y * cos));
            points[i] = new Point(point.X + origin.X, point.Y + origin.Y);
        }

        return points;
    }

    /// <summary>
    /// Gets the smallest <see cref="Rectangle"/> containing the specified rectangle rotated around the specified origin.
    /// </summary>
    /// <remarks>
    /// The same as a <see cref="Rectangle"/> built from the points of <see cref="Rotate(Rectangle, Rotation, Point)"/>, without the array.
    /// </remarks>
    /// <param name="rect">The <see cref="Rectangle"/> to rotate.</param>
    /// <param name="rotation">The rotation.</param>
    /// <param name="origin">The origin to rotate around. [0,0] if not set.</param>
    /// <returns>The bounds of the rotated rectangle.</returns>
    internal static Rectangle GetRotatedBounds(this in Rectangle rect, Rotation rotation, Point origin = new())
    {
        float sin = MathF.Sin(rotation.Radians);
        float cos = MathF.Cos(rotation.Radians);

        // Same operations as Rotate, so both give the same bits
        float left = rect.Location.X - origin.X;
        float top = rect.Location.Y - origin.Y;
        float right = (rect.Location.X + rect.Size.Width) - origin.X;
        float bottom = (rect.Location.Y + rect.Size.Height) - origin.Y;

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        AddCorner(left, top);
        AddCorner(right, top);
        AddCorner(right, bottom);
        AddCorner(left, bottom);

        return new Rectangle(minX, minY, maxX - minX, maxY - minY);

        void AddCorner(float x, float y)
        {
            float rotatedX = ((x * cos) - (y * sin)) + origin.X;
            float rotatedY = ((x * sin) + (y * cos)) + origin.Y;

            minX = Math.Min(minX, rotatedX);
            minY = Math.Min(minY, rotatedY);
            maxX = Math.Max(maxX, rotatedX);
            maxY = Math.Max(maxY, rotatedY);
        }
    }

    #endregion
}