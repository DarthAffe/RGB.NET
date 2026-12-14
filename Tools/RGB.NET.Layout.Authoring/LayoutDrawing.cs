// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Provides what is needed to draw layouts, so the tool and the editor draw them the same way.
/// </summary>
public static class LayoutDrawing
{
    #region Methods

    /// <summary>
    /// Gets the area of the device and every LED.
    /// </summary>
    /// <param name="layout">The layout, with the variant already applied.</param>
    /// <returns>The area in mm, at least 1 mm wide and high.</returns>
    public static Rectangle GetBounds(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        float left = 0, top = 0;
        float right = Math.Max(layout.Width, 0), bottom = Math.Max(layout.Height, 0);
        foreach (LedLayout led in layout.Leds)
        {
            left = Math.Min(left, led.X);
            top = Math.Min(top, led.Y);
            right = Math.Max(right, led.X + Math.Max(led.Width, 0));
            bottom = Math.Max(bottom, led.Y + Math.Max(led.Height, 0));
        }

        // Nothing to draw is still something to look at
        return new Rectangle(left, top, Math.Max(right - left, 1), Math.Max(bottom - top, 1));
    }

    /// <summary>
    /// Gets the labels to try for a LED, from the longest to the shortest.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <returns>The labels, each as its lines.</returns>
    public static IEnumerable<string[]> GetLabels(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        return GetLabelsIterator(id);
    }

    private static IEnumerable<string[]> GetLabelsIterator(string id)
    {
        // "Keyboard_Escape" is "Escape", the device type is known
        int separator = id.IndexOf('_');
        string name = (separator >= 0) && (separator < (id.Length - 1)) ? id[(separator + 1)..] : id;
        yield return [name];

        // Split at the word that gives the shortest lines, "GraveAccent" "AndTilde"
        int split = -1;
        for (int i = 1; i < name.Length; i++)
            if ((char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) || (char.IsDigit(name[i]) && !char.IsDigit(name[i - 1])))
                if ((split < 0) || (Math.Max(i, name.Length - i) < Math.Max(split, name.Length - split)))
                    split = i;

        if (split > 0)
            yield return [name[..split], name[split..]];

        // Only the number of numbered ids like "LedStripe12", a keyboard has keys that are only numbers
        int digits = name.Length;
        while ((digits > 0) && char.IsDigit(name[digits - 1])) digits--;
        if ((separator < 0) && (digits > 0) && (digits < name.Length))
            yield return [name[digits..]];
    }

    /// <summary>
    /// Gets the LEDs to mark as having a problem in a variant.
    /// </summary>
    /// <remarks>
    /// Problems of the base count for the LEDs the variant does not change. Missing images are no problem of a LED.
    /// </remarks>
    /// <param name="layout">The layout, without a variant applied.</param>
    /// <param name="variant">The variant that is drawn, <see cref="KeyboardLayoutType.Unknown"/> for the base.</param>
    /// <param name="problems">The problems found by the <see cref="LayoutChecker"/>.</param>
    /// <returns>The ids of the LEDs, ignoring the case.</returns>
    public static IReadOnlySet<string> GetMarkedLeds(DeviceLayout layout, KeyboardLayoutType variant, IEnumerable<LayoutProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(problems);

        HashSet<string> own = new(StringComparer.OrdinalIgnoreCase);
        if (layout.Variants.TryGetValue(variant, out LayoutVariant? applied))
        {
            own.UnionWith(applied.Leds.Select(x => x.Id));
            own.UnionWith(applied.RemovedLeds);
        }

        HashSet<string> marked = new(StringComparer.OrdinalIgnoreCase);
        foreach (LayoutProblem problem in problems)
        {
            if ((problem.Led == null) || (problem.Kind is LayoutProblemKind.Load or LayoutProblemKind.MissingImage)) continue;

            if ((problem.Variant == variant) || ((problem.Variant == KeyboardLayoutType.Unknown) && !own.Contains(problem.Led)))
                marked.Add(problem.Led);
        }

        return marked;
    }

    #endregion
}
