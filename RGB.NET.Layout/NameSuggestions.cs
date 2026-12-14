using System;
using System.Collections.Generic;

namespace RGB.NET.Layout;

/// <summary>
/// Finds the name that was most likely meant by a misspelled one.
/// </summary>
internal static class NameSuggestions
{
    #region Methods

    /// <summary>
    /// Finds the candidate closest to the specified name.
    /// </summary>
    /// <remarks>
    /// A candidate that only differs in case always wins. Otherwise a candidate needs at most one edit per three characters, a swap of two neighbors counts as one edit.
    /// Names shorter than three characters are only matched by case.
    /// </remarks>
    /// <param name="name">The misspelled name.</param>
    /// <param name="candidates">The valid names.</param>
    /// <returns>The closest candidate or <c>null</c> if none is close enough.</returns>
    internal static string? Find(string name, IEnumerable<string> candidates)
    {
        int maxDistance = name.Length / 3;

        string? best = null;
        int bestDistance = int.MaxValue;
        foreach (string candidate in candidates)
        {
            if (string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase)) return candidate;

            // Every missing or extra character is an edit, so most candidates are too far off without comparing them
            if (Math.Abs(name.Length - candidate.Length) > maxDistance) continue;

            int distance = GetDistance(name, candidate);
            if ((distance <= maxDistance) && (distance < bestDistance))
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// Gets the " Did you mean 'x'?" part of an error message.
    /// </summary>
    /// <param name="name">The misspelled name.</param>
    /// <param name="candidates">The valid names.</param>
    /// <returns>The hint with a leading space or an empty string if no candidate is close enough.</returns>
    internal static string GetHint(string name, IEnumerable<string> candidates)
    {
        string? suggestion = Find(name, candidates);
        return suggestion == null ? string.Empty : $" Did you mean '{suggestion}'?";
    }

    // Optimal string alignment distance, ignoring the case
    private static int GetDistance(string a, string b)
    {
        // Three rows are enough, a swap looks two rows back
        int length = b.Length + 1;
        Span<int> rows = length <= 128 ? stackalloc int[length * 3] : new int[length * 3];
        Span<int> beforePrevious = rows[..length];
        Span<int> previous = rows.Slice(length, length);
        Span<int> current = rows[(length * 2)..];

        for (int j = 0; j < length; j++) previous[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = char.ToUpperInvariant(a[i - 1]) == char.ToUpperInvariant(b[j - 1]) ? 0 : 1;
                int distance = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);

                if ((i > 1) && (j > 1)
                 && (char.ToUpperInvariant(a[i - 1]) == char.ToUpperInvariant(b[j - 2]))
                 && (char.ToUpperInvariant(a[i - 2]) == char.ToUpperInvariant(b[j - 1])))
                    distance = Math.Min(distance, beforePrevious[j - 2] + 1);

                current[j] = distance;
            }

            Span<int> reused = beforePrevious;
            beforePrevious = previous;
            previous = current;
            current = reused;
        }

        return previous[b.Length];
    }

    #endregion
}
