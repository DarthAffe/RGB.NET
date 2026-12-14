using System;
using System.Globalization;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Reads and writes lengths like a layout does: a number is mm, "1.5u" is units.
/// </summary>
public static class LengthText
{
    #region Methods

    /// <summary>
    /// Reads a length typed by someone, like "12.5", "12.5 mm", "1.5u" or "1,5u".
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The number of the length.</param>
    /// <param name="isUnits"><c>true</c> if the length is in units, <c>false</c> if it is in mm.</param>
    /// <returns><c>true</c> if the text is a length; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? text, out double value, out bool isUnits)
    {
        value = 0;
        isUnits = false;
        if (string.IsNullOrWhiteSpace(text)) return false;

        ReadOnlySpan<char> span = text.AsSpan().Trim();
        if (span.EndsWith("mm", StringComparison.OrdinalIgnoreCase))
            span = span[..^2].TrimEnd();
        else if (span.EndsWith("u", StringComparison.OrdinalIgnoreCase))
        {
            span = span[..^1].TrimEnd();
            isUnits = true;
        }

        // A comma is a decimal separator as well, nobody types thousands here
        string number = span.Contains('.') ? span.ToString() : span.ToString().Replace(',', '.');
        return double.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    /// <summary>
    /// Reads a length typed by someone in mm, exactly like a layout reads it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="unit">The size of a unit in mm in the direction of the length.</param>
    /// <param name="value">The length in mm.</param>
    /// <returns><c>true</c> if the text is a length; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? text, float unit, out float value)
    {
        if (!TryParse(text, out double number, out bool isUnits))
        {
            value = 0;
            return false;
        }

        value = isUnits ? Snapping.Units(number, unit) : (float)number;
        return float.IsFinite(value);
    }

    /// <summary>
    /// Writes a length like a layout does: in units if that is exact with up to two decimals, otherwise in mm.
    /// </summary>
    /// <param name="value">The length in mm.</param>
    /// <param name="unit">The size of a unit in mm in the direction of the length.</param>
    /// <returns>The text, like "1.5u" or "12.5".</returns>
    public static string Format(float value, float unit)
    {
        if ((value != 0) && (unit > 0) && float.IsFinite(value))
        {
            double units = Math.Round(value / (double)unit, 2);
            if ((units != 0) && (Snapping.Units(units, unit) == value))
                return $"{units.ToString("0.##", CultureInfo.InvariantCulture)}u";
        }

        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Writes a length for a layout in the JSON format: a number for mm, a string for units.
    /// </summary>
    /// <param name="value">The number of the length.</param>
    /// <param name="isUnits"><c>true</c> if the length is in units.</param>
    /// <returns>The JSON of the length.</returns>
    public static string ToJson(double value, bool isUnits)
    {
        string number = value.ToString(CultureInfo.InvariantCulture);
        return isUnits ? $"\"{number}u\"" : number;
    }

    #endregion
}
