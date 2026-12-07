// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <summary>
/// Represents a rectangle defined by it is position and it is size.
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
    [JsonIgnore]
    public Point Center => new(Location.X + (Size.Width / 2.0f), Location.Y + (Size.Height / 2.0f));

    /// <summary>
    /// Gets a bool indicating whether both, the width and the height of the rectangle is greater than zero.
    /// <c>True</c> if the rectangle has a width or a height of zero; otherwise, <c>false</c>.
    /// </summary>
    [JsonIgnore]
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
    /// Initializes a new instance of the <see cref="Rectangle" /> class using the specified <see cref="Rectangle" />s.
    /// The <see cref="Location" /> and <see cref="Size" /> is calculated to completely contain all rectangles provided as parameters.
    /// </summary>
    /// <param name="rectangles">The <see cref="Rectangle" />s used to calculate the <see cref="Location" /> and <see cref="Size" />.</param>
    public Rectangle(params ReadOnlySpan<Rectangle> rectangles)
        : this(GetBounds(rectangles))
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
    /// Initializes a new instance of the <see cref="Rectangle" /> class using the specified <see cref="Point" />s.
    /// The <see cref="Location" /> and <see cref="Size" /> is calculated to contain all points provided as parameters.
    /// </summary>
    /// <param name="points">The <see cref="Point" />s used to calculate the <see cref="Location" /> and <see cref="Size" />.</param>
    public Rectangle(params ReadOnlySpan<Point> points)
        : this(GetBounds(points))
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
        Bounds bounds = new();
        foreach (Rectangle rectangle in rectangles)
            bounds.Add(rectangle);

        return bounds.ToBounds();
    }

    private static (Point location, Size size) GetBounds(ReadOnlySpan<Rectangle> rectangles)
    {
        Bounds bounds = new();
        foreach (Rectangle rectangle in rectangles)
            bounds.Add(rectangle);

        return bounds.ToBounds();
    }

    private static (Point location, Size size) GetBounds(IEnumerable<Point> points)
    {
        Bounds bounds = new();
        foreach (Point point in points)
            bounds.Add(point);

        return bounds.ToBounds();
    }

    private static (Point location, Size size) GetBounds(ReadOnlySpan<Point> points)
    {
        Bounds bounds = new();
        foreach (Point point in points)
            bounds.Add(point);

        return bounds.ToBounds();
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
    /// Returns this <see cref="Rectangle"/> normalized to the specified reference.
    /// </summary>
    /// <remarks>
    /// [0, 0] is the top-left corner of the reference and [1, 1] the bottom-right corner.
    /// If the reference has no width or height, the rectangle covers [0..1] on that axis, so its center is 0.5.
    /// </remarks>
    /// <param name="reference">The reference used for normalization.</param>
    /// <returns>The normalized rectangle.</returns>
    public Rectangle NormalizeTo(Rectangle reference)
    {
        (float x, float width) = Normalize(Location.X, Size.Width, reference.Location.X, reference.Size.Width);
        (float y, float height) = Normalize(Location.Y, Size.Height, reference.Location.Y, reference.Size.Height);
        return new Rectangle(x, y, width, height);
    }

    private static (float Position, float Extent) Normalize(float position, float extent, float referencePosition, float referenceExtent)
        => referenceExtent == 0 ? (0, 1) : ((position - referencePosition) / referenceExtent, extent / referenceExtent);

    /// <summary>
    /// Converts the <see cref="Location"/>- and <see cref="Size"/>-position of this <see cref="Rectangle"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="Location"/> and <see cref="Size"/>  of this <see cref="Rectangle"/>. For example "[Location: [X: 100, Y: 10], Size: [Width: 20, Height: [40]]".</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"[Location: {Location}, Size: {Size}]");

    #endregion

    private struct Bounds()
    {
        private bool _hasPoint;
        private float _left = float.MaxValue;
        private float _top = float.MaxValue;
        private float _right = float.MinValue;
        private float _bottom = float.MinValue;

        public void Add(Point point)
        {
            _hasPoint = true;
            _left = Math.Min(_left, point.X);
            _top = Math.Min(_top, point.Y);
            _right = Math.Max(_right, point.X);
            _bottom = Math.Max(_bottom, point.Y);
        }

        public void Add(Rectangle rectangle)
        {
            _hasPoint = true;
            _left = Math.Min(_left, rectangle.Location.X);
            _top = Math.Min(_top, rectangle.Location.Y);
            _right = Math.Max(_right, rectangle.Location.X + rectangle.Size.Width);
            _bottom = Math.Max(_bottom, rectangle.Location.Y + rectangle.Size.Height);
        }

        public readonly (Point location, Size size) ToBounds()
            => _hasPoint ? InitializeFromPoints(new Point(_left, _top), new Point(_right, _bottom)) : InitializeFromPoints(new Point(0, 0), new Point(0, 0));
    }
}