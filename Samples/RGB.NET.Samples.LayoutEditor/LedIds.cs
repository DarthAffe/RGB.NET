using System;
using System.Collections.Generic;
using System.Linq;
using RGB.NET.Core;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// Contains the names of the <see cref="LedId"/>s a layout can use.
/// </summary>
internal static class LedIds
{
    #region Constants

    private static readonly LedId[] IDS = [.. Enum.GetValues<LedId>().Where(id => id != LedId.Invalid).Distinct().Order()];

    private static readonly Dictionary<string, LedId> BY_NAME = Enum.GetNames<LedId>()
                                                                    .Where(name => name != nameof(LedId.Invalid))
                                                                    .ToDictionary(name => name, Enum.Parse<LedId>, StringComparer.OrdinalIgnoreCase);

    #endregion

    #region Properties & Fields

    public static IReadOnlyList<string> Names { get; } = [.. BY_NAME.OrderBy(entry => entry.Value).Select(entry => entry.Key)];

    #endregion

    #region Methods

    // the same lookup the layout uses: the name ignoring the case, never a number
    public static bool TryGet(string name, out LedId id) => BY_NAME.TryGetValue(name.Trim(), out id);

    /// <summary>
    /// Gets the first unused id after the specified one, like Keyboard_F2 after Keyboard_F1.
    /// </summary>
    public static LedId Next(LedId? after, IReadOnlySet<LedId> used)
    {
        int start = after == null ? Array.IndexOf(IDS, LedId.Custom1) : Array.IndexOf(IDS, after.Value) + 1;
        for (int i = 0; i < IDS.Length; i++)
        {
            LedId id = IDS[(start + i) % IDS.Length];
            if (!used.Contains(id)) return id;
        }

        return LedId.Custom1;
    }

    #endregion
}
