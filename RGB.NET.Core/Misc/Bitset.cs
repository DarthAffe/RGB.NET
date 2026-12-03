using System;
using System.Numerics;

namespace RGB.NET.Core;

/// <summary>
/// Offers helpers for bitsets stored as <see cref="ulong"/>-words.
/// </summary>
/// <remarks>
/// Bit n is bit (n % 64) of word (n / 64).
/// </remarks>
internal static class Bitset
{
    #region Methods

    /// <summary>
    /// Gets the number of words needed to store the specified number of bits.
    /// </summary>
    /// <param name="bitCount">The number of bits.</param>
    /// <returns>The number of words.</returns>
    public static int GetWordCount(int bitCount) => (bitCount + 63) >> 6;

    /// <summary>
    /// Sets the specified bit.
    /// </summary>
    /// <param name="bits">The bitset.</param>
    /// <param name="index">The index of the bit.</param>
    public static void Set(Span<ulong> bits, int index) => bits[index >> 6] |= 1UL << index;

    /// <summary>
    /// Checks whether the specified bit is set.
    /// </summary>
    /// <param name="bits">The bitset.</param>
    /// <param name="index">The index of the bit.</param>
    /// <returns><c>true</c> if the bit is set; otherwise, <c>false</c>.</returns>
    public static bool IsSet(ReadOnlySpan<ulong> bits, int index) => (bits[index >> 6] & (1UL << index)) != 0;

    /// <summary>
    /// Sets the first <paramref name="bitCount"/> bits and clears all others.
    /// </summary>
    /// <param name="bits">The bitset.</param>
    /// <param name="bitCount">The number of bits to set.</param>
    public static void SetAll(Span<ulong> bits, int bitCount)
    {
        int fullWords = bitCount >> 6;
        bits[..fullWords].Fill(ulong.MaxValue);
        bits[fullWords..].Clear();

        int remainingBits = bitCount & 63;
        if (remainingBits > 0)
            bits[fullWords] = (1UL << remainingBits) - 1;
    }

    /// <summary>
    /// ORs the bits of <paramref name="source"/> into <paramref name="destination"/>.
    /// </summary>
    /// <param name="destination">The bitset to modify.</param>
    /// <param name="source">The bits to add.</param>
    public static void Or(Span<ulong> destination, ReadOnlySpan<ulong> source)
    {
        for (int i = 0; i < source.Length; i++)
            destination[i] |= source[i];
    }

    /// <summary>
    /// Checks whether any bit is set.
    /// </summary>
    /// <param name="bits">The bitset.</param>
    /// <returns><c>true</c> if at least one bit is set; otherwise, <c>false</c>.</returns>
    public static bool Any(ReadOnlySpan<ulong> bits) => bits.ContainsAnyExcept(0UL);

    /// <summary>
    /// Gets the number of set bits.
    /// </summary>
    /// <param name="bits">The bitset.</param>
    /// <returns>The number of set bits.</returns>
    public static int Count(ReadOnlySpan<ulong> bits)
    {
        int count = 0;
        foreach (ulong word in bits)
            count += BitOperations.PopCount(word);

        return count;
    }

    #endregion
}
