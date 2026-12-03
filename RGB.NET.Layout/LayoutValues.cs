using System;
using System.Globalization;

namespace RGB.NET.Layout;

/// <summary>
/// Resolves the values of a layout file, including the relative syntax of LED positions and sizes.
/// </summary>
internal static class LayoutValues
{
    #region Constants

    internal const string DEFAULT_X = "+";
    internal const string DEFAULT_Y = "=";
    internal const string DEFAULT_SIZE = "1.0";

    #endregion

    #region Methods

    /// <summary>
    /// Resolves a position relative to the previous LED.
    /// </summary>
    /// <remarks>
    /// "=" keeps its position, "+n" places the LED after it, "-n" before it and "~n" aligns both ends.
    /// The optional n is a gap in mm, everything else is an absolute position in mm.
    /// </remarks>
    /// <param name="value">The position as written in the layout.</param>
    /// <param name="lastPosition">The position of the previous LED.</param>
    /// <param name="lastSize">The size of the previous LED.</param>
    /// <param name="size">The size of the LED the position is resolved for.</param>
    /// <param name="position">The resolved position.</param>
    /// <returns><c>true</c> if <paramref name="value"/> is valid; otherwise, <c>false</c>.</returns>
    internal static bool TryResolvePosition(string value, float lastPosition, float lastSize, float size, out float position)
    {
        position = 0;

        string text = Normalize(value);
        if (text.Length == 0) return true;

        char op = text[0];
        if (op == '=')
        {
            position = lastPosition;
            return text.Length == 1;
        }

        if ((op != '+') && (op != '-') && (op != '~'))
            return TryParseNumber(text, out position);

        float gap = 0;
        if ((text.Length > 1) && !TryParseNumber(text.AsSpan(1), out gap)) return false;

        position = op switch
        {
            '+' => lastPosition + lastSize + gap,
            '-' => lastPosition - size - gap,
            _ => (lastPosition + lastSize) - size - gap
        };
        return true;
    }

    /// <summary>
    /// Resolves a size given in mm ("12mm") or in units of the device ("1.5").
    /// </summary>
    /// <param name="value">The size as written in the layout.</param>
    /// <param name="unitSize">The size of one unit in mm.</param>
    /// <param name="size">The resolved size in mm.</param>
    /// <returns><c>true</c> if <paramref name="value"/> is valid; otherwise, <c>false</c>.</returns>
    internal static bool TryResolveSize(string value, float unitSize, out float size)
    {
        size = 0;

        string text = Normalize(value);
        if (text.Length == 0) return true;

        if (text.EndsWith("mm", StringComparison.OrdinalIgnoreCase))
            return TryParseNumber(text.AsSpan(0, text.Length - 2), out size);

        if (!TryParseNumber(text, out float units)) return false;

        size = unitSize * units;
        return true;
    }

    /// <summary>
    /// Gets the text a position is written as.
    /// </summary>
    /// <remarks>
    /// That is the descriptive value as long as it still resolves to <paramref name="value"/>, otherwise the absolute position.
    /// </remarks>
    /// <param name="descriptive">The descriptive value of the LED, if any.</param>
    /// <param name="value">The position of the LED.</param>
    /// <param name="lastPosition">The position of the previous LED.</param>
    /// <param name="lastSize">The size of the previous LED.</param>
    /// <param name="size">The size of the LED.</param>
    /// <param name="resolved">The position the text resolves to on load. It is only different from <paramref name="value"/> if a negative position cannot be written exactly.</param>
    /// <returns>The text that resolves to <paramref name="value"/> on load.</returns>
    internal static string DescribePosition(string? descriptive, float value, float lastPosition, float lastSize, float size, out float resolved)
    {
        resolved = value;

        if ((descriptive != null) && TryResolvePosition(descriptive, lastPosition, lastSize, size, out float descriptiveValue) && descriptiveValue.Equals(value))
            return descriptive;

        if (!float.IsNegative(value)) return Format(value);

        // A negative number would be read as "-n", so it is written as a gap to the previous LED
        float end = lastPosition + lastSize;
        float gap = value - end;
        for (int i = 0; (i < 4) && ((end + gap) != value); i++)
            gap = (end + gap) < value ? float.BitIncrement(gap) : float.BitDecrement(gap);

        resolved = end + gap;
        return $"+{Format(gap)}";
    }

    /// <summary>
    /// Gets the text a size is written as.
    /// </summary>
    /// <remarks>
    /// That is the descriptive value as long as it still resolves to <paramref name="value"/>, otherwise the size in mm.
    /// </remarks>
    /// <param name="descriptive">The descriptive value of the LED, if any.</param>
    /// <param name="value">The size of the LED in mm.</param>
    /// <param name="unitSize">The size of one unit in mm.</param>
    /// <returns>The text that resolves to <paramref name="value"/> on load.</returns>
    internal static string DescribeSize(string? descriptive, float value, float unitSize)
    {
        if ((descriptive != null) && TryResolveSize(descriptive, unitSize, out float resolved) && resolved.Equals(value))
            return descriptive;

        return $"{Format(value)}mm";
    }

    /// <summary>
    /// Formats a number in the invariant culture to parse back to the same value.
    /// </summary>
    /// <param name="value">The number to format.</param>
    /// <returns>The formatted number.</returns>
    internal static string Format(float value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Parses a finite number in the invariant culture.
    /// </summary>
    /// <param name="value">The text to parse.</param>
    /// <param name="result">The parsed number.</param>
    /// <returns><c>true</c> if <paramref name="value"/> is a finite number; otherwise, <c>false</c>.</returns>
    internal static bool TryParseNumber(ReadOnlySpan<char> value, out float result)
        => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && float.IsFinite(result);

    private static string Normalize(string value) => value.Replace(" ", string.Empty, StringComparison.Ordinal).Trim();

    #endregion
}
