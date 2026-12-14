// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Represents a part of a <see cref="ShapeFigure"/>: a line or a cubic curve from the end of the segment before it to its own end.
/// </summary>
public readonly record struct ShapeSegment
{
    #region Properties & Fields

    /// <summary>
    /// Gets the point the segment ends at.
    /// </summary>
    public ShapePoint End { get; init; }

    /// <summary>
    /// Gets the first control point of a curve, a line has none.
    /// </summary>
    public ShapePoint Control1 { get; init; }

    /// <summary>
    /// Gets the second control point of a curve, a line has none.
    /// </summary>
    public ShapePoint Control2 { get; init; }

    /// <summary>
    /// Gets a value indicating whether the segment is a cubic curve, it is a line otherwise.
    /// </summary>
    public bool IsCurve { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a line.
    /// </summary>
    /// <param name="end">The point the line ends at.</param>
    /// <returns>The line.</returns>
    public static ShapeSegment Line(ShapePoint end) => new() { End = end };

    /// <summary>
    /// Creates a cubic curve.
    /// </summary>
    /// <param name="control1">The first control point.</param>
    /// <param name="control2">The second control point.</param>
    /// <param name="end">The point the curve ends at.</param>
    /// <returns>The curve.</returns>
    public static ShapeSegment Curve(ShapePoint control1, ShapePoint control2, ShapePoint end) => new() { Control1 = control1, Control2 = control2, End = end, IsCurve = true };

    /// <summary>
    /// Gets the point at a position of the segment.
    /// </summary>
    /// <param name="start">The point the segment starts at, the end of the segment before it.</param>
    /// <param name="t">The position, 0 is the start and 1 the end.</param>
    /// <returns>The point.</returns>
    public ShapePoint PointAt(ShapePoint start, double t)
    {
        // The ends are exact, so the end of a segment is the start of the next one
        if (t <= 0) return start;
        if (t >= 1) return End;
        if (!IsCurve) return ShapePoint.Lerp(start, End, t);

        double u = 1 - t;
        return ((u * u * u) * start) + ((3 * u * u * t) * Control1) + ((3 * u * t * t) * Control2) + ((t * t * t) * End);
    }

    /// <summary>
    /// Splits the segment at a position, the two parts are the same line or curve.
    /// </summary>
    /// <param name="start">The point the segment starts at, the end of the segment before it.</param>
    /// <param name="t">The position, 0 is the start and 1 the end.</param>
    /// <returns>The part before and the part after the position.</returns>
    public (ShapeSegment First, ShapeSegment Second) Split(ShapePoint start, double t)
    {
        if (!IsCurve)
        {
            ShapePoint middle = ShapePoint.Lerp(start, End, t);
            return (Line(middle), Line(End));
        }

        // de Casteljau
        ShapePoint p01 = ShapePoint.Lerp(start, Control1, t);
        ShapePoint p12 = ShapePoint.Lerp(Control1, Control2, t);
        ShapePoint p23 = ShapePoint.Lerp(Control2, End, t);
        ShapePoint p012 = ShapePoint.Lerp(p01, p12, t);
        ShapePoint p123 = ShapePoint.Lerp(p12, p23, t);
        ShapePoint point = ShapePoint.Lerp(p012, p123, t);

        return (Curve(p01, p012, point), Curve(p123, p23, End));
    }

    /// <summary>
    /// Gets the part of the segment between two positions.
    /// </summary>
    /// <param name="start">The point the segment starts at, the end of the segment before it.</param>
    /// <param name="from">The position the part starts at.</param>
    /// <param name="to">The position the part ends at, after <paramref name="from"/>.</param>
    /// <returns>The part, it starts at the point at <paramref name="from"/>.</returns>
    public ShapeSegment Part(ShapePoint start, double from, double to)
    {
        if (!IsCurve) return Line(PointAt(start, to));

        ShapeSegment first = to >= 1 ? this : Split(start, to).First;
        if (from <= 0) return first;

        // The position in the first part is relative to its length
        return first.Split(start, from / to).Second;
    }

    /// <summary>
    /// Moves every point of the segment.
    /// </summary>
    /// <param name="transform">Changes a point.</param>
    /// <returns>The moved segment.</returns>
    public ShapeSegment Transform(Func<ShapePoint, ShapePoint> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);

        return IsCurve ? Curve(transform(Control1), transform(Control2), transform(End)) : Line(transform(End));
    }

    #endregion
}
