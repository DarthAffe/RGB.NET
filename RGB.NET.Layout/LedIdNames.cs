using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Resolves the names of <see cref="LedId"/>s, ignoring the case.
/// </summary>
internal static class LedIdNames
{
    #region Constants

    private static readonly FrozenDictionary<string, LedId> NAMES = CreateNames();

    #endregion

    #region Methods

    /// <summary>
    /// Tries to get the <see cref="LedId"/> with the specified name.
    /// </summary>
    /// <param name="name">The name of the id. The case and surrounding whitespace are ignored.</param>
    /// <param name="id">The id if the name is known; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if the name is known; otherwise, <c>false</c>.</returns>
    internal static bool TryGet(string name, out LedId id) => NAMES.TryGetValue(name.Trim(), out id);

    private static FrozenDictionary<string, LedId> CreateNames()
    {
        string[] names = Enum.GetNames<LedId>();
        LedId[] values = Enum.GetValues<LedId>();

        Dictionary<string, LedId> result = new(names.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < names.Length; i++)
            if (values[i] != LedId.Invalid)
                result[names[i]] = values[i];

        return result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    #endregion
}
