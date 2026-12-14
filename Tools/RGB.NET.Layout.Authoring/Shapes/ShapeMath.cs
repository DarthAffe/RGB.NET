using System;

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Solves the equations of lines and curves.
/// </summary>
internal static class ShapeMath
{
    #region Constants

    // Smaller coefficients are 0, the numbers are mm or 0 to 1
    private const double EPSILON = 1e-12;

    #endregion

    #region Methods

    /// <summary>
    /// Solves a t² + b t + c = 0.
    /// </summary>
    /// <param name="a">The factor of t².</param>
    /// <param name="b">The factor of t.</param>
    /// <param name="c">The constant.</param>
    /// <param name="roots">Gets the roots between 0 and 1, without 0 and 1. Needs room for 2.</param>
    /// <returns>The number of roots.</returns>
    public static int SolveQuadratic(double a, double b, double c, Span<double> roots)
    {
        int count = 0;
        if (Math.Abs(a) < EPSILON)
        {
            if (Math.Abs(b) >= EPSILON) Add(-c / b, roots, ref count);
            return count;
        }

        double discriminant = (b * b) - (4 * a * c);
        if (discriminant < 0) return 0;

        double root = Math.Sqrt(discriminant);
        Add((-b + root) / (2 * a), roots, ref count);
        if (root > 0) Add((-b - root) / (2 * a), roots, ref count);
        return count;
    }

    /// <summary>
    /// Finds where a cubic curve in one dimension has its extremes, where its derivative is 0.
    /// </summary>
    /// <param name="p0">The start.</param>
    /// <param name="p1">The first control point.</param>
    /// <param name="p2">The second control point.</param>
    /// <param name="p3">The end.</param>
    /// <param name="roots">Gets the positions between 0 and 1, without 0 and 1. Needs room for 2.</param>
    /// <returns>The number of positions.</returns>
    public static int GetCubicExtremes(double p0, double p1, double p2, double p3, Span<double> roots)
    {
        // The derivative divided by 3 is a t² + b t + c
        double a = -p0 + (3 * p1) - (3 * p2) + p3;
        double b = 2 * (p0 - (2 * p1) + p2);
        double c = p1 - p0;
        return SolveQuadratic(a, b, c, roots);
    }

    private static void Add(double t, Span<double> roots, ref int count)
    {
        if ((t > 0) && (t < 1)) roots[count++] = t;
    }

    /// <summary>
    /// Finds where a function changes from below 0 to 0 or above, or back, between two positions it is monotonic between.
    /// </summary>
    /// <param name="function">The function.</param>
    /// <param name="from">The first position.</param>
    /// <param name="to">The second position, after <paramref name="from"/>.</param>
    /// <returns>The first position that is on the side of <paramref name="to"/>.</returns>
    public static double FindChange(Func<double, double> function, double from, double to)
    {
        bool side = function(to) >= 0;
        for (int i = 0; i < 64; i++)
        {
            double middle = (from + to) / 2;
            if ((middle <= from) || (middle >= to)) break;

            if ((function(middle) >= 0) == side)
                to = middle;
            else
                from = middle;
        }

        return to;
    }

    #endregion
}
