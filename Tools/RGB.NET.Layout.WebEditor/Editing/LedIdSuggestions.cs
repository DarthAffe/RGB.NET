using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents a suggested text with a note shown next to it.
/// </summary>
/// <param name="Value">The suggested text.</param>
/// <param name="Note">What the suggestion is, like "next free" or "in use"; <c>null</c> for nothing.</param>
public readonly record struct Suggestion(string Value, string? Note = null);

/// <summary>
/// Finds the LED ids that fit a typed text, there are too many to list them all.
/// Without a text it lists the next free ids and the families of ids, like Mouse1 to Mouse128, to start from.
/// </summary>
public static class LedIdSuggestions
{
    #region Constants

    private const int DEFAULT_COUNT = 30;

    private const string NEXT_FREE = "next free";
    private const string IN_USE = "in use";

    #endregion

    #region Properties & Fields

    // Like "Mouse" for Mouse1 to Mouse128 or "Keyboard_" for the keys, in the order of LedId
    private static readonly Lazy<ImmutableArray<LedIdFamily>> FAMILIES = new(CreateFamilies);

    #endregion

    #region Methods

    /// <summary>
    /// Finds the ids that contain a text for a layout. The next free ids of the device come first, then the ids that start with the text and the ones that contain it,
    /// in the order of <see cref="LedId"/>. Ids the layout uses are marked.
    /// Without a text the next free ids are followed by the first id of every family, the ones of the device first.
    /// </summary>
    /// <param name="text">The typed text, the case is ignored.</param>
    /// <param name="layout">The layout as it is shown, <c>null</c> for none.</param>
    /// <param name="count">The maximum number of ids with a text, without one every family is listed.</param>
    /// <returns>The ids with what they are.</returns>
    public static ImmutableArray<Suggestion> Find(string? text, DeviceLayout? layout, int count = DEFAULT_COUNT)
    {
        text = text?.Trim() ?? "";

        HashSet<string> used = new(layout?.Leds.Select(x => x.Id) ?? [], StringComparer.OrdinalIgnoreCase);
        List<LedIdFamily> families = GetFamilies(layout, used);

        // The next free ids of the families the device uses, the typed text can be the family or the start of the id
        List<Suggestion> suggestions = [];
        foreach (LedIdFamily family in families.Where(x => x.IsNumbered && (x.Prefix.StartsWith(text, StringComparison.OrdinalIgnoreCase) || text.StartsWith(x.Prefix, StringComparison.OrdinalIgnoreCase))))
            if (family.Names.FirstOrDefault(x => !used.Contains(x)) is { } free && free.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                suggestions.Add(new Suggestion(free, NEXT_FREE));

        if (text.Length == 0)
        {
            // Where to start, the families of the device first
            IEnumerable<LedIdFamily> all = families.Concat(FAMILIES.Value.Except(families));
            suggestions.AddRange(all.Select(x => new Suggestion(x.Names[0], x.Description)));
            return Distinct(suggestions, int.MaxValue);
        }

        IEnumerable<string> starting = LedIdCatalog.Names.Where(x => x.StartsWith(text, StringComparison.OrdinalIgnoreCase));

        // "Escape" is found as "Keyboard_Escape" as well
        IEnumerable<string> containing = LedIdCatalog.Names.Where(x => !x.StartsWith(text, StringComparison.OrdinalIgnoreCase) && x.Contains(text, StringComparison.OrdinalIgnoreCase));

        suggestions.AddRange(starting.Concat(containing).Take(count).Select(x => new Suggestion(x, used.Contains(x) ? IN_USE : null)));
        return Distinct(suggestions, count);
    }

    // The family of the device type first, then the ones the layout uses
    private static List<LedIdFamily> GetFamilies(DeviceLayout? layout, HashSet<string> used)
    {
        List<LedIdFamily> families = [];
        if ((layout != null) && (layout.Type is not (RGBDeviceType.None or RGBDeviceType.Unknown or RGBDeviceType.All)))
        {
            string type = layout.Type.ToString();
            families.AddRange(FAMILIES.Value.Where(x => string.Equals(x.Prefix.TrimEnd('_'), type, StringComparison.Ordinal)));
        }

        foreach (LedIdFamily family in FAMILIES.Value)
            if (!families.Contains(family) && family.Names.Any(used.Contains))
                families.Add(family);

        return families;
    }

    // The first one of an id is kept, the next free one is not listed as the start of its family again
    private static ImmutableArray<Suggestion> Distinct(List<Suggestion> suggestions, int count)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        return [.. suggestions.Where(x => seen.Add(x.Value)).Take(count)];
    }

    private static ImmutableArray<LedIdFamily> CreateFamilies()
    {
        Dictionary<string, List<string>> families = new(StringComparer.Ordinal);
        List<string> order = [];
        foreach (string name in LedIdCatalog.Names)
        {
            string prefix = GetPrefix(name);
            if (!families.TryGetValue(prefix, out List<string>? names))
            {
                families[prefix] = names = [];
                order.Add(prefix);
            }

            names.Add(name);
        }

        return [.. order.Select(x => new LedIdFamily(x, [.. families[x]]))];
    }

    // "Keyboard_" for the keys, "Mouse" for Mouse1
    private static string GetPrefix(string name)
    {
        int separator = name.IndexOf('_', StringComparison.Ordinal);
        if (separator > 0) return name[..(separator + 1)];

        return name.TrimEnd("0123456789".ToCharArray());
    }

    #endregion

    #region Types

    // The ids that start the same, numbered ones like Mouse1 to Mouse128 are counted up
    private sealed record LedIdFamily(string Prefix, ImmutableArray<string> Names)
    {
        public bool IsNumbered { get; } = (Names.Length > 1) && !Prefix.EndsWith('_');

        public string? Description => Names.Length == 1 ? null
                                    : IsNumbered ? $"to {Names[^1]}"
                                    : $"{Names.Length} ids, {Prefix}…";
    }

    #endregion
}
