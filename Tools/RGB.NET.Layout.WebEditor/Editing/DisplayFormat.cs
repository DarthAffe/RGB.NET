using System;
using System.Globalization;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Formats values to show them.
/// </summary>
public static class DisplayFormat
{
    #region Constants

    // Smaller differences to a quarter unit are rounding
    private const double UNIT_TOLERANCE = 0.0005;

    #endregion

    #region Methods

    /// <summary>
    /// Formats a number with at most two decimals.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The formatted number.</returns>
    public static string Number(double value)
    {
        // Too large for a decimal, nobody measures that
        if (!double.IsFinite(value) || (Math.Abs(value) >= 1e15)) return value.ToString(CultureInfo.InvariantCulture);

        // Rounded as it is written, 28.575 is 28.58 and not 28.57 like the 28.574999… of the double. No "-0".
        decimal written = decimal.Parse(value.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
        decimal rounded = Math.Round(written, 2, MidpointRounding.AwayFromZero);
        return (rounded == 0 ? 0 : rounded).ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Formats a length in mm, with the units as well if it is a multiple of a quarter unit, like "28.58 mm (1.5u)".
    /// </summary>
    /// <param name="value">The length in mm.</param>
    /// <param name="unit">The size of a unit in mm.</param>
    /// <returns>The formatted length.</returns>
    public static string Length(double value, double unit)
    {
        string mm = $"{Number(value)} mm";
        if ((unit <= 0) || (mm == "0 mm")) return mm;

        double units = value / unit;
        double quarters = Math.Round(units * 4) / 4;
        return Math.Abs(units - quarters) < UNIT_TOLERANCE ? $"{mm} ({Number(quarters)}u)" : mm;
    }

    #endregion
}
