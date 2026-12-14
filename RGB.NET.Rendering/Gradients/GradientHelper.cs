// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Offers some extensions and helper-methods for gradient related things.
/// </summary>
internal static class GradientHelper
{
    #region Methods

    /// <summary>
    /// Calculates the offset of the specified point on a linear gradient from start to end.
    /// </summary>
    /// <remarks>
    /// The point is projected onto the line through both points.
    /// The offset is 0 at the start, 1 at the end and negative before the start.
    /// </remarks>
    /// <param name="startPoint">The start of the gradient.</param>
    /// <param name="endPoint">The end of the gradient.</param>
    /// <param name="point">The point to calculate the offset of.</param>
    /// <returns>The offset of the point, or 0 if start and end are the same.</returns>
    public static float CalculateLinearGradientOffset(Point startPoint, Point endPoint, Point point)
    {
        float directionX = endPoint.X - startPoint.X;
        float directionY = endPoint.Y - startPoint.Y;
        float lengthSquared = (directionX * directionX) + (directionY * directionY);
        if (lengthSquared <= 0) return 0;

        return (((point.X - startPoint.X) * directionX) + ((point.Y - startPoint.Y) * directionY)) / lengthSquared;
    }

    /// <summary>
    /// Calculates the distance between two points.
    /// </summary>
    /// <param name="point1">The first point.</param>
    /// <param name="point2">The second point.</param>
    /// <returns>The distance between the points.</returns>
    public static float CalculateDistance(Point point1, Point point2)
    {
        float x = point1.X - point2.X;
        float y = point1.Y - point2.Y;
        return MathF.Sqrt((y * y) + (x * x));
    }

    #endregion
}
