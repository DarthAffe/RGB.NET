// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Lists the names of the <see cref="LedId"/>s a layout can use.
/// </summary>
public static class LedIdCatalog
{
    #region Constants

    // Shorter runs of numbered ids are listed one by one
    private const int MIN_RANGE_LENGTH = 3;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the names of all ids except <see cref="LedId.Invalid"/>, in the order of <see cref="LedId"/>.
    /// </summary>
    public static IReadOnlyList<string> Names => LedIdNames.Names;

    #endregion

    #region Methods

    /// <summary>
    /// Lists the names of the ids containing the specified text.
    /// </summary>
    /// <param name="filter">The text the names have to contain, the case is ignored. All names if <c>null</c> or empty.</param>
    /// <param name="expand"><c>true</c> to list every name; <c>false</c> to list numbered ids that follow each other as a range like "LedStripe1..LedStripe2048".</param>
    /// <returns>The names in the order of <see cref="LedId"/>.</returns>
    public static IEnumerable<string> List(string? filter = null, bool expand = false)
    {
        string? rangeStart = null;
        string? rangeEnd = null;
        int rangeLength = 0;

        foreach (string name in Names)
        {
            if (!string.IsNullOrEmpty(filter) && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;

            if (expand)
            {
                yield return name;
                continue;
            }

            if ((rangeEnd != null) && Follows(rangeEnd, name))
            {
                rangeEnd = name;
                rangeLength++;
                continue;
            }

            foreach (string entry in GetRange(rangeStart, rangeEnd, rangeLength))
                yield return entry;

            rangeStart = rangeEnd = name;
            rangeLength = 1;
        }

        foreach (string entry in GetRange(rangeStart, rangeEnd, rangeLength))
            yield return entry;
    }

    /// <summary>
    /// Finds the id name closest to a misspelled one.
    /// </summary>
    /// <param name="name">The misspelled name.</param>
    /// <returns>The closest name or <c>null</c> if none is close enough.</returns>
    public static string? Suggest(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return NameSuggestions.Find(name, Names);
    }

    private static IEnumerable<string> GetRange(string? start, string? end, int length)
    {
        if ((start == null) || (end == null)) yield break;

        if (length >= MIN_RANGE_LENGTH)
        {
            yield return $"{start}..{end}";
            yield break;
        }

        // A short run is listed one by one, it is at most two names
        yield return start;
        if (length > 1) yield return end;
    }

    // "Fan2" follows "Fan1"
    private static bool Follows(string previous, string name)
    {
        (string previousPrefix, int previousNumber) = Split(previous);
        (string prefix, int number) = Split(name);

        return (number > 0) && (previousNumber > 0) && (number == (previousNumber + 1)) && string.Equals(prefix, previousPrefix, StringComparison.Ordinal);
    }

    private static (string Prefix, int Number) Split(string name)
    {
        int index = name.Length;
        while ((index > 0) && char.IsAsciiDigit(name[index - 1])) index--;

        return ((index < name.Length) && int.TryParse(name.AsSpan(index), out int number)) ? (name[..index], number) : (name, 0);
    }

    #endregion
}
