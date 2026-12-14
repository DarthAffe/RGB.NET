using System;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the grid LEDs are moved and resized on.
/// </summary>
public enum SnapMode
{
    /// <summary>
    /// A quarter of the unit, like the keys of a keyboard.
    /// </summary>
    QuarterUnit,

    /// <summary>
    /// Whole mm.
    /// </summary>
    Millimeter,

    /// <summary>
    /// No grid, values are only cleaned up.
    /// </summary>
    Off
}

/// <summary>
/// Puts lengths on the grid of a <see cref="SnapMode"/>.
/// </summary>
public static class Snapping
{
    #region Constants

    // Differences this small are rounding of floats, not something someone set
    private const double CLEAN_TOLERANCE = 0.0001;

    #endregion

    #region Methods

    /// <summary>
    /// Puts a length on the grid.
    /// </summary>
    /// <param name="value">The length in mm.</param>
    /// <param name="unit">The size of a unit in mm in the direction of the length.</param>
    /// <param name="mode">The grid.</param>
    /// <returns>The length on the grid in mm.</returns>
    public static float Snap(double value, float unit, SnapMode mode)
        => mode switch
        {
            SnapMode.QuarterUnit when unit > 0 => Units(Math.Round((value / unit) * 4) / 4, unit),
            SnapMode.Millimeter => NoNegativeZero((float)Math.Round(value)),
            _ => Clean(value, unit)
        };

    /// <summary>
    /// Gets the distance a LED is moved by with the arrow keys.
    /// </summary>
    /// <param name="unit">The size of a unit in mm in the direction of the move.</param>
    /// <param name="mode">The grid.</param>
    /// <param name="isLarge"><c>true</c> for the larger step, with shift held.</param>
    /// <returns>The distance in mm.</returns>
    public static float GetStep(float unit, SnapMode mode, bool isLarge)
        => mode switch
        {
            SnapMode.QuarterUnit when unit > 0 => Units(isLarge ? 1 : 0.25, unit),
            SnapMode.Millimeter => isLarge ? 10 : 1,
            _ => isLarge ? 1 : 0.1f
        };

    /// <summary>
    /// Gets the smallest size a LED is resized to.
    /// </summary>
    /// <param name="unit">The size of a unit in mm in the direction of the size.</param>
    /// <param name="mode">The grid.</param>
    /// <returns>The size in mm.</returns>
    public static float GetMinimumSize(float unit, SnapMode mode) => GetStep(unit, mode, false);

    /// <summary>
    /// Removes the rounding of floats from a length, so 0.25u moved by 1u is 1.25u and not a float next to it.
    /// </summary>
    /// <remarks>
    /// Lengths close to a hundredth of the unit become exactly what "1.25u" is read as, others close to a µm become exactly that.
    /// </remarks>
    /// <param name="value">The length in mm.</param>
    /// <param name="unit">The size of a unit in mm in the direction of the length.</param>
    /// <returns>The cleaned length in mm.</returns>
    public static float Clean(double value, float unit)
    {
        if (!double.IsFinite(value)) return (float)value;

        if (unit > 0)
        {
            double units = Math.Round((value / unit) * 100) / 100;
            float inUnits = Units(units, unit);
            if (Math.Abs(inUnits - value) < CLEAN_TOLERANCE) return inUnits;
        }

        double micrometers = Math.Round(value, 3);
        return NoNegativeZero(Math.Abs(micrometers - value) < CLEAN_TOLERANCE ? (float)micrometers : (float)value);
    }

    /// <summary>
    /// Gets a length in units in mm, exactly like a layout reads it.
    /// </summary>
    /// <param name="units">The length in units.</param>
    /// <param name="unit">The size of a unit in mm.</param>
    /// <returns>The length in mm.</returns>
    public static float Units(double units, float unit) => NoNegativeZero((float)((double)(float)units * unit));

    // "-0" is no length anyone writes
    private static float NoNegativeZero(float value) => value == 0 ? 0 : value;

    #endregion
}
