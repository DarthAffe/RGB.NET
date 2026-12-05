// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Slices a shape into pieces along straight cuts, like a light bar into its LEDs. Curves are split where a cut crosses them, so the pieces keep them.
/// </summary>
public static class ShapeSlicer
{
    #region Constants

    // Crossings closer than this are the same point, in the units of the outline
    private const double TOUCH = 1e-7;

    // Pieces smaller than this are left over from cuts along an edge or through a corner
    private const double MIN_AREA = 1e-9;

    #endregion

    #region Methods

    /// <summary>
    /// Slices an outline of one figure along cuts. Each cut is a line that has to start and end outside the shape and cuts every piece it crosses.
    /// </summary>
    /// <param name="outline">The outline, like in mm.</param>
    /// <param name="cuts">The cuts, in the units of the outline.</param>
    /// <param name="error">The reason the outline cannot be sliced, like a cut that ends inside it; otherwise <c>null</c>.</param>
    /// <returns>The pieces, one figure each, in the order they are found. Empty if the outline cannot be sliced.</returns>
    public static ImmutableArray<ShapeOutline> Slice(ShapeOutline outline, IReadOnlyList<(ShapePoint A, ShapePoint B)> cuts, out string? error)
    {
        ArgumentNullException.ThrowIfNull(outline);
        ArgumentNullException.ThrowIfNull(cuts);

        error = outline.Figures.Length switch
        {
            0 => "The shape is empty.",
            > 1 => "The shape has holes or several parts, only a shape of one part can be sliced.",
            _ => null
        };
        if (error != null) return [];

        List<ShapeFigure> pieces = [outline.Figures[0]];
        for (int i = 0; i < cuts.Count; i++)
        {
            (ShapePoint a, ShapePoint b) = cuts[i];
            if (a.DistanceTo(b) < TOUCH)
            {
                error = $"Cut {i + 1} has no length.";
                return [];
            }

            List<ShapeFigure> next = [];
            bool isCrossed = false;
            foreach (ShapeFigure piece in pieces)
            {
                if (!TryCut(piece, a, b, out List<ShapeFigure>? parts))
                {
                    error = $"Cut {i + 1} has to start and end outside the shape.";
                    return [];
                }

                if (parts == null)
                    next.Add(piece);
                else
                {
                    isCrossed = true;
                    next.AddRange(parts);
                }
            }

            if (!isCrossed)
            {
                error = $"Cut {i + 1} does not cross the shape.";
                return [];
            }

            pieces = next;
        }

        return [.. pieces.Select(x => new ShapeOutline([x]))];
    }

    // Parts is null if the cut does not cross the piece, false if it ends inside
    private static bool TryCut(ShapeFigure piece, ShapePoint a, ShapePoint b, out List<ShapeFigure>? parts)
    {
        parts = null;

        double length = a.DistanceTo(b);
        ShapePoint direction = (b - a) * (1 / length);
        ShapePoint normal = new(-direction.Y, direction.X);

        List<Crossing> crossings = FindCrossings(piece, a, direction, normal);
        RemoveTouches(crossings);

        // A cut that starts inside has an odd number of crossings before its start, the even-odd rule
        int before = crossings.Count(x => x.Along <= TOUCH);
        int after = crossings.Count(x => x.Along >= (length - TOUCH));
        if (((before % 2) != 0) || ((after % 2) != 0)) return false;

        List<Crossing> used = [.. crossings.Where(x => (x.Along > TOUCH) && (x.Along < (length - TOUCH)))];
        if (used.Count == 0) return true;

        // Along the cut the shape is inside between the first and the second crossing, the third and the fourth, ...
        int[] partners = new int[used.Count];
        int[] order = [.. Enumerable.Range(0, used.Count).OrderBy(x => used[x].Along)];
        for (int i = 0; i < order.Length; i += 2)
        {
            partners[order[i]] = order[i + 1];
            partners[order[i + 1]] = order[i];
        }

        // Every piece goes along the outline to a crossing, along the cut to its partner and on along the outline from there
        parts = [];
        bool[] isVisited = new bool[used.Count];
        for (int first = 0; first < used.Count; first++)
        {
            if (isVisited[first]) continue;

            List<ShapeSegment> segments = [];
            int current = first;
            for (int steps = 0; steps <= used.Count; steps++)
            {
                isVisited[current] = true;
                AddBoundary(piece, used, current, segments);

                int partner = partners[(current + 1) % used.Count];
                segments.Add(ShapeSegment.Line(used[partner].Point));
                current = partner;
                if (current == first) break;
            }

            if (current != first) return false;

            if (Clean(segments) is { } part)
                parts.Add(part);
        }

        return true;
    }

    private static List<Crossing> FindCrossings(ShapeFigure piece, ShapePoint a, ShapePoint direction, ShapePoint normal)
    {
        double Side(ShapePoint point) => ((point.X - a.X) * normal.X) + ((point.Y - a.Y) * normal.Y);

        List<Crossing> crossings = [];
        Span<double> breaks = stackalloc double[4];
        Span<double> roots = stackalloc double[2];
        for (int i = 0; i < piece.Segments.Length; i++)
        {
            ShapePoint start = piece.GetStart(i);
            ShapeSegment segment = piece.Segments[i];
            double Distance(double t) => Side(segment.PointAt(start, t));

            // A curve is cut up where its distance to the cut turns, so every part crosses at most once
            int count = 0;
            breaks[count++] = 0;
            if (segment.IsCurve)
            {
                int rootCount = ShapeMath.GetCubicExtremes(Side(start), Side(segment.Control1), Side(segment.Control2), Side(segment.End), roots);
                if ((rootCount == 2) && (roots[1] < roots[0])) (roots[0], roots[1]) = (roots[1], roots[0]);
                for (int j = 0; j < rootCount; j++)
                    breaks[count++] = roots[j];
            }

            breaks[count++] = 1;

            // 0 counts as above, a corner on the cut is crossed once or touched twice
            for (int j = 1; j < count; j++)
                if ((Distance(breaks[j - 1]) >= 0) != (Distance(breaks[j]) >= 0))
                {
                    double t = ShapeMath.FindChange(Distance, breaks[j - 1], breaks[j]);
                    ShapePoint point = segment.PointAt(start, t);
                    crossings.Add(new Crossing(i, t, point, ((point.X - a.X) * direction.X) + ((point.Y - a.Y) * direction.Y)));
                }
        }

        return crossings;
    }

    // A corner that only touches the cut is crossed twice at the same point
    private static void RemoveTouches(List<Crossing> crossings)
    {
        bool isRemoved = true;
        while (isRemoved && (crossings.Count >= 2))
        {
            isRemoved = false;
            for (int i = 0; i < crossings.Count; i++)
            {
                int next = (i + 1) % crossings.Count;
                if (crossings[i].Point.DistanceTo(crossings[next].Point) >= TOUCH) continue;

                crossings.RemoveAt(Math.Max(i, next));
                crossings.RemoveAt(Math.Min(i, next));
                isRemoved = true;
                break;
            }
        }
    }

    // The outline from a crossing to the next one
    private static void AddBoundary(ShapeFigure piece, List<Crossing> used, int index, List<ShapeSegment> segments)
    {
        Crossing from = used[index];
        Crossing to = used[(index + 1) % used.Count];
        int count = piece.Segments.Length;
        int start = segments.Count;

        if ((from.Segment == to.Segment) && (to.T > from.T) && (index != (used.Count - 1)))
            segments.Add(piece.Segments[from.Segment].Part(piece.GetStart(from.Segment), from.T, to.T));
        else
        {
            if (from.T < 1) segments.Add(piece.Segments[from.Segment].Part(piece.GetStart(from.Segment), from.T, 1));

            for (int i = (from.Segment + 1) % count; i != to.Segment; i = (i + 1) % count)
                segments.Add(piece.Segments[i]);

            if (to.T > 0) segments.Add(piece.Segments[to.Segment].Part(piece.GetStart(to.Segment), 0, to.T));
        }

        // The crossing is exact, so the cut starts where the outline ends
        if (segments.Count > start)
            segments[^1] = segments[^1] with { End = to.Point };
    }

    // Lines without length are left out, pieces without area too
    private static ShapeFigure? Clean(List<ShapeSegment> segments)
    {
        List<ShapeSegment> cleaned = [];
        for (int i = 0; i < segments.Count; i++)
        {
            ShapePoint start = cleaned.Count > 0 ? cleaned[^1].End : segments[^1].End;
            if (!segments[i].IsCurve && (segments[i].End.DistanceTo(start) < TOUCH)) continue;

            cleaned.Add(segments[i]);
        }

        if (cleaned.Count < 2) return null;

        ShapeFigure figure = new(cleaned);
        return Math.Abs(figure.Area) < MIN_AREA ? null : figure;
    }

    #endregion

    // Where the outline crosses a cut: the segment, the position in it, the point and the distance from the start of the cut
    private readonly record struct Crossing(int Segment, double T, ShapePoint Point, double Along);
}
