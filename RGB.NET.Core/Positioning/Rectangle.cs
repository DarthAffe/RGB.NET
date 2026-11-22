// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace RGB.NET.Core;

/// <summary>
/// Represents a rectangle defined by it's position and it's size.
/// </summary>
/// <param name="Location">The <see cref="Point"/> representing the top-left corner of the <see cref="Rectangle"/>.</param>
/// <param name="Size">The <see cref="Core.Size"/> of the <see cref="Rectangle"/>.</param>
[DebuggerDisplay("[Location: {Location}, Size: {Size}]")]
public readonly record struct Rectangle(Point Location, Size Size)
{
    #region Properties & Fields

    /// <summary>
    /// Gets a new <see cref="Point"/> representing the center-point of the <see cref="Rectangle"/>.
    /// </summary>
    public Point Center => new(Location.X + (Size.Width / 2.0f), Location.Y + (Size.Height / 2.0f));

    /// <summary>
    /// Gets a bool indicating if both, the width and the height of the rectangle is greater than zero.
    /// <c>True</c> if the rectangle has a width or a height of zero; otherwise, <c>false</c>.
    /// </summary>
    public bool IsEmpty => (Size.Width <= FloatExtensions.TOLERANCE) || (Size.Height <= FloatExtensions.TOLERANCE);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Rectangle" /> class using the provided values for <see cref="Location" /> ans <see cref="Size" />.
    /// </summary>
    /// <param name="x">The x-value of the <see cref="Location" /> of this <see cref="Rectangle" />.</param>
    /// <param name="y">The y-value of the <see cref="Location" />-position of this <see cref="Rectangle" />.</param>
    /// <param name="width">The width of the <see cref="Core.Size"/> of this <see cref="Rectangle" />.</param>
    /// <param name="height">The height of the <see cref="Core.Size"/> of this <see cref="Rectangle" />.</param>
    public Rectangle(float x, float y, float width, float height)
        : this(new Point(x, y), new Size(width, height))
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Rectangle"/> class using the <see cref="Location"/>(0,0) and the specified <see cref="Core.Size"/>.
    /// </summary>
    /// <param name="size">The size of of this <see cref="Rectangle" />.</param>
    public Rectangle(Size size)
        : this(new Point(), size)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Rectangle" /> class using the specified array of <see cref="Rectangle" />.
    /// The <see cref="Location" /> and <see cref="Size" /> is calculated to completely contain all rectangles provided as parameters.
    /// </summary>
    /// <param name="rectangles">The array of <see cref="Rectangle" /> used to calculate the <see cref="Location" /> and <see cref="Size" />.</param>
    public Rectangle(params Rectangle[] rectangles)
        : this(rectangles.AsEnumerable())
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Rectangle"/> class using the specified list of <see cref="Rectangle"/>.
    /// The <see cref="Location"/> and <see cref="Size"/> is calculated to completely contain all rectangles provided as parameters.
    /// </summary>
    /// <param name="rectangles">The list of <see cref="Rectangle"/> used to calculate the <see cref="Location"/> and <see cref="Size"/>.</param>
    public Rectangle(IEnumerable<Rectangle> rectangles)
        : this(GetBounds(rectangles))
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Rectangle" /> class using the specified array of <see cref="Point" />.
    /// The <see cref="Location" /> and <see cref="Size" /> is calculated to contain all points provided as parameters.
    /// </summary>
    /// <param name="points">The array of <see cref="Point" /> used to calculate the <see cref="Location" /> and <see cref="Size" />.</param>
    public Rectangle(params Point[] points)
        : this(points.AsEnumerable())
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Rectangle" /> class using the specified list of <see cref="Point" />.
    /// The <see cref="Location" /> and <see cref="Size" /> is calculated to contain all points provided as parameters.
    /// </summary>
    /// <param name="points">The list of <see cref="Point" /> used to calculate the <see cref="Location" /> and <see cref="Size" />.</param>
    public Rectangle(IEnumerable<Point> points)
        : this(GetBounds(points))
    { }

    private Rectangle((Point location, Size size) bounds)
        : this(bounds.location, bounds.size)
    { }

    #endregion

    #region Methods

    private static (Point location, Size size) GetBounds(IEnumerable<Rectangle> rectangles)
    {
        bool hasPoint = false;
        float posX = float.MaxValue;
        float posY = float.MaxValue;
        float posX2 = float.MinValue;
        float posY2 = float.MinValue;

        foreach (Rectangle rectangle in rectangles)
        {
            hasPoint = true;
            posX = Math.Min(posX, rectangle.Location.X);
            posY = Math.Min(posY, rectangle.Location.Y);
            posX2 = Math.Max(posX2, rectangle.Location.X + rectangle.Size.Width);
            posY2 = Math.Max(posY2, rectangle.Location.Y + rectangle.Size.Height);
        }

        return hasPoint ? InitializeFromPoints(new Point(posX, posY), new Point(posX2, posY2)) : InitializeFromPoints(new Point(0, 0), new Point(0, 0));
    }

    private static (Point location, Size size) GetBounds(IEnumerable<Point> points)
    {
        bool hasPoint = false;
        float posX = float.MaxValue;
        float posY = float.MaxValue;
        float posX2 = float.MinValue;
        float posY2 = float.MinValue;

        foreach (Point point in points)
        {
            hasPoint = true;
            posX = Math.Min(posX, point.X);
            posY = Math.Min(posY, point.Y);
            posX2 = Math.Max(posX2, point.X);
            posY2 = Math.Max(posY2, point.Y);
        }

        return hasPoint ? InitializeFromPoints(new Point(posX, posY), new Point(posX2, posY2)) : InitializeFromPoints(new Point(0, 0), new Point(0, 0));
    }

    private static (Point location, Size size) InitializeFromPoints(Point point1, Point point2)
    {
        float posX = Math.Min(point1.X, point2.X);
        float posY = Math.Min(point1.Y, point2.Y);
        float width = Math.Max(point1.X, point2.X) - posX;
        float height = Math.Max(point1.Y, point2.Y) - posY;

        return (new Point(posX, posY), new Size(width, height));
    }

    /// <summary>
    /// Tests whether the specified <see cref="Rectangle"/> is equal to this <see cref="Rectangle"/> within the specified tolerance.
    /// </summary>
    /// <param name="other">The rectangle to test.</param>
    /// <param name="tolerance">The maximum difference allowed per component.</param>
    /// <returns><c>true</c> if <paramref name="other" /> is close to this <see cref="Rectangle" />; otherwise, <c>false</c>.</returns>
    public bool IsCloseTo(Rectangle other, float tolerance = FloatExtensions.TOLERANCE)
        => Location.IsCloseTo(other.Location, tolerance) && Size.IsCloseTo(other.Size, tolerance);

    /// <summary>
    /// Converts the <see cref="Location"/>- and <see cref="Size"/>-position of this <see cref="Rectangle"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="Location"/> and <see cref="Size"/>  of this <see cref="Rectangle"/>. For example "[Location: [X: 100, Y: 10], Size: [Width: 20, Height: [40]]".</returns>
    public override string ToString() => $"[Location: {Location}, Size: {Size}]";

    #endregion

    #region Operators

    // DarthAffe 20.02.2021: Used for normalization
    /// <summary>
    /// Returns a <see cref="Rectangle"/> normalized to the specified reference.
    /// [0, 0] is the top-left corner of the reference and [1, 1] the bottom-right corner.
    /// </summary>
    /// <param name="rectangle1">The rectangle to normalize.</param>
    /// <param name="rectangle2">The reference used for normalization.</param>
    /// <returns>A normalized rectangle.</returns>
    public static Rectangle operator /(Rectangle rectangle1, Rectangle rectangle2)
    {
        float x = (rectangle1.Location.X - rectangle2.Location.X) / rectangle2.Size.Width;
        float y = (rectangle1.Location.Y - rectangle2.Location.Y) / rectangle2.Size.Height;
        Size size = rectangle1.Size / rectangle2.Size;
        return new Rectangle(new Point(x, y), size);
    }

    #endregion
}