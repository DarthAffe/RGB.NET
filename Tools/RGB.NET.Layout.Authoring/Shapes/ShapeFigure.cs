// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Represents a closed figure of a <see cref="ShapeOutline"/>: segments that go around once.
/// </summary>
/// <remarks>
/// The figure starts at the end of its last segment, so segment i goes from the end of segment i - 1 to its own end
/// and the ends of the segments are the points of the figure.
/// </remarks>
public sealed class ShapeFigure
{
    #region Constants

    // Gauss-Legendre with 3 points, exact for the polynomials of degree 5 the area of a cubic curve is
    private static readonly (double T, double Weight)[] GAUSS =
    [
        (0.5 - (0.5 * 0.7745966692414834), 5.0 / 18),
        (0.5, 8.0 / 18),
        (0.5 + (0.5 * 0.7745966692414834), 5.0 / 18)
    ];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the segments, the last one ends where the first one starts.
    /// </summary>
    public ImmutableArray<ShapeSegment> Segments { get; }

    /// <summary>
    /// Gets the point the figure starts at, the end of the last segment.
    /// </summary>
    public ShapePoint Start => Segments[^1].End;

    /// <summary>
    /// Gets the area the figure covers.
    /// </summary>
    public ShapeBounds Bounds
    {
        get
        {
            ShapeBounds bounds = new(Start.X, Start.Y, 0, 0);
            for (int i = 0; i < Segments.Length; i++)
                bounds = bounds.Include(GetBounds(GetStart(i), Segments[i]));

            return bounds;
        }
    }

    /// <summary>
    /// Gets the area of the figure in square units of its points, positive if it goes clockwise on the screen (y down).
    /// </summary>
    public double Area
    {
        get
        {
            double sum = 0;
            for (int i = 0; i < Segments.Length; i++)
            {
                ShapePoint start = GetStart(i);
                ShapeSegment segment = Segments[i];
                if (!segment.IsCurve)
                {
                    sum += (start.X * segment.End.Y) - (segment.End.X * start.Y);
                    continue;
                }

                foreach ((double t, double weight) in GAUSS)
                {
                    ShapePoint point = segment.PointAt(start, t);
                    ShapePoint derivative = GetDerivative(start, segment, t);
                    sum += weight * ((point.X * derivative.Y) - (point.Y * derivative.X));
                }
            }

            return sum / 2;
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ShapeFigure"/> class.
    /// </summary>
    /// <param name="segments">The segments, the last one ends where the first one starts.</param>
    public ShapeFigure(IEnumerable<ShapeSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);

        Segments = [.. segments];
        if (Segments.IsEmpty) throw new ArgumentException("A figure needs at least one segment.", nameof(segments));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the point a segment starts at, the end of the segment before it.
    /// </summary>
    /// <param name="index">The index of the segment.</param>
    /// <returns>The point.</returns>
    public ShapePoint GetStart(int index) => Segments[((index % Segments.Length) + Segments.Length - 1) % Segments.Length].End;

    /// <summary>
    /// Moves every point of the figure.
    /// </summary>
    /// <param name="transform">Changes a point.</param>
    /// <returns>The moved figure.</returns>
    public ShapeFigure Transform(Func<ShapePoint, ShapePoint> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);

        ShapeSegment[] segments = new ShapeSegment[Segments.Length];
        for (int i = 0; i < segments.Length; i++)
            segments[i] = Segments[i].Transform(transform);

        return new ShapeFigure(segments);
    }

    /// <summary>
    /// Gets the figure as points, curves become lines. A line back to the start is left out.
    /// </summary>
    /// <param name="curveSegments">The number of lines a curve becomes.</param>
    /// <returns>The points, starting with the <see cref="Start"/>.</returns>
    public ImmutableArray<ShapePoint> Flatten(int curveSegments)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(curveSegments, 1);

        ImmutableArray<ShapePoint>.Builder points = ImmutableArray.CreateBuilder<ShapePoint>();
        points.Add(Start);
        for (int i = 0; i < Segments.Length; i++)
        {
            ShapeSegment segment = Segments[i];
            if (!segment.IsCurve)
            {
                if (i < (Segments.Length - 1)) points.Add(segment.End);
                continue;
            }

            ShapePoint start = GetStart(i);
            for (int j = 1; j < curveSegments; j++)
                points.Add(segment.PointAt(start, (double)j / curveSegments));

            points.Add(segment.End);
        }

        return points.ToImmutable();
    }

    /// <summary>
    /// Gets the area a segment covers, with the bulges of a curve.
    /// </summary>
    /// <param name="start">The point the segment starts at.</param>
    /// <param name="segment">The segment.</param>
    /// <returns>The area.</returns>
    public static ShapeBounds GetBounds(ShapePoint start, ShapeSegment segment)
    {
        ShapeBounds bounds = new ShapeBounds(start.X, start.Y, 0, 0).Include(segment.End);
        if (!segment.IsCurve) return bounds;

        // The curve bulges out where its derivative is 0 in x or y
        Span<double> roots = stackalloc double[4];
        int count = ShapeMath.GetCubicExtremes(start.X, segment.Control1.X, segment.Control2.X, segment.End.X, roots);
        count += ShapeMath.GetCubicExtremes(start.Y, segment.Control1.Y, segment.Control2.Y, segment.End.Y, roots[count..]);
        for (int i = 0; i < count; i++)
            bounds = bounds.Include(segment.PointAt(start, roots[i]));

        return bounds;
    }

    private static ShapePoint GetDerivative(ShapePoint start, ShapeSegment segment, double t)
    {
        double u = 1 - t;
        return ((3 * u * u) * (segment.Control1 - start)) + ((6 * u * t) * (segment.Control2 - segment.Control1)) + ((3 * t * t) * (segment.End - segment.Control2));
    }

    #endregion
}
