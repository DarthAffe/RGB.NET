using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Finds the LED ids that fit a typed text, there are too many to list them all.
/// </summary>
public static class LedIdSuggestions
{
    #region Constants

    private const int DEFAULT_COUNT = 30;

    #endregion

    #region Methods

    /// <summary>
    /// Finds the ids that contain a text, the ones that start with it first.
    /// </summary>
    /// <param name="text">The typed text, the case is ignored.</param>
    /// <param name="count">The maximum number of ids.</param>
    /// <returns>The ids, in the order of <see cref="RGB.NET.Core.LedId"/> within the ones that start with the text and the others.</returns>
    public static ImmutableArray<string> Find(string? text, int count = DEFAULT_COUNT)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0) return [];

        IEnumerable<string> starting = LedIdCatalog.Names.Where(x => x.StartsWith(text, StringComparison.OrdinalIgnoreCase));

        // "Escape" is found as "Keyboard_Escape" as well
        IEnumerable<string> containing = LedIdCatalog.Names.Where(x => !x.StartsWith(text, StringComparison.OrdinalIgnoreCase) && x.Contains(text, StringComparison.OrdinalIgnoreCase));

        return [.. starting.Concat(containing).Take(count)];
    }

    #endregion
}
