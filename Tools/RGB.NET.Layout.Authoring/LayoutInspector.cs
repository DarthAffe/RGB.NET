// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Globalization;
using System.Text;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Shows the resolved values of a layout.
/// </summary>
public static class LayoutInspector
{
    #region Methods

    /// <summary>
    /// Lists the LEDs of the layout as tab-separated values with the columns id, x, y, w, h and shape.
    /// </summary>
    /// <remarks>
    /// Positions and sizes are in mm, rounded to three decimals. Variants are not applied, use <see cref="DeviceLayout.GetVariant"/> for that.
    /// </remarks>
    /// <param name="layout">The layout to list.</param>
    /// <returns>The table with a header line, every line ends with a line break.</returns>
    public static string ToTable(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        StringBuilder builder = new("id\tx\ty\tw\th\tshape\n");
        foreach (LedLayout led in layout.Leds)
            builder.Append(led.Id).Append('\t')
                   .Append(Format(led.X)).Append('\t')
                   .Append(Format(led.Y)).Append('\t')
                   .Append(Format(led.Width)).Append('\t')
                   .Append(Format(led.Height)).Append('\t')
                   .Append(led.Shape).Append('\n');

        return builder.ToString();
    }

    // "-0" would only confuse
    private static string Format(float value)
    {
        string text = value.ToString("0.###", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    #endregion
}
