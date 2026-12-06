using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Resolves the names of <see cref="LedId"/>s, ignoring the case.
/// </summary>
/// <remarks>
/// Layouts read their LED ids with it, use it to read LED ids from other files the same way.
/// </remarks>
public static class LedIdNames
{
    #region Constants

    private static readonly FrozenDictionary<string, (LedId Id, string Name)> NAMES = CreateNames();

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the names of all ids except <see cref="LedId.Invalid"/> in the order of <see cref="LedId"/>.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = Enum.GetNames<LedId>().Where(x => x != nameof(LedId.Invalid)).ToArray().AsReadOnly();

    #endregion

    #region Methods

    /// <summary>
    /// Tries to get the <see cref="LedId"/> with the specified name.
    /// </summary>
    /// <param name="name">The name of the id. The case and surrounding whitespace are ignored.</param>
    /// <param name="id">The id if the name is known; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if the name is known; otherwise, <c>false</c>.</returns>
    public static bool TryGet(string name, out LedId id)
    {
        ArgumentNullException.ThrowIfNull(name);

        bool found = NAMES.TryGetValue(name.Trim(), out (LedId Id, string Name) entry);
        id = entry.Id;
        return found;
    }

    /// <summary>
    /// Tries to get the name of an id as it is written in <see cref="LedId"/>.
    /// </summary>
    /// <param name="name">The name of the id. The case and surrounding whitespace are ignored.</param>
    /// <param name="exactName">The name as it is written in <see cref="LedId"/> if the name is known; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if the name is known; otherwise, <c>false</c>.</returns>
    public static bool TryGetName(string name, [NotNullWhen(true)] out string? exactName)
    {
        ArgumentNullException.ThrowIfNull(name);

        exactName = NAMES.TryGetValue(name.Trim(), out (LedId Id, string Name) entry) ? entry.Name : null;
        return exactName != null;
    }

    private static FrozenDictionary<string, (LedId, string)> CreateNames()
    {
        string[] names = Enum.GetNames<LedId>();
        LedId[] values = Enum.GetValues<LedId>();

        Dictionary<string, (LedId, string)> result = new(names.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < names.Length; i++)
            if (values[i] != LedId.Invalid)
                result[names[i]] = (values[i], names[i]);

        return result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    #endregion
}
