using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Devices.CoolerMaster.Helper;

/// <summary>
/// Offers helper-methods to turn the position tables of the devices into frozen mappings.
/// </summary>
internal static class LedMappingHelper
{
    #region Methods

    /// <summary>
    /// Creates the frozen mappings of the specified tables.
    /// </summary>
    /// <remarks>
    /// A table used for several keys is converted once. The keys share its mapping.
    /// </remarks>
    /// <typeparam name="TKey">The type of the key the mappings are looked up by.</typeparam>
    /// <param name="tables">The tables by their key.</param>
    /// <returns>The mappings by their key.</returns>
    /// <exception cref="ArgumentException">A table maps two LEDs to the same position.</exception>
    internal static FrozenDictionary<TKey, LedMapping<(int row, int column)>> Create<TKey>(ReadOnlySpan<(TKey key, Dictionary<LedId, (int row, int column)> table)> tables)
        where TKey : notnull
    {
        Dictionary<Dictionary<LedId, (int row, int column)>, LedMapping<(int row, int column)>> converted = new(ReferenceEqualityComparer.Instance);
        Dictionary<TKey, LedMapping<(int row, int column)>> mappings = [];

        foreach ((TKey key, Dictionary<LedId, (int row, int column)> table) in tables)
        {
            if (!converted.TryGetValue(table, out LedMapping<(int row, int column)>? mapping))
            {
                mapping = [];
                foreach ((LedId ledId, (int row, int column) position) in table)
                    mapping.Add(ledId, position);

                converted.Add(table, mapping.Freeze());
            }

            mappings.Add(key, mapping);
        }

        return mappings.ToFrozenDictionary();
    }

    #endregion
}
