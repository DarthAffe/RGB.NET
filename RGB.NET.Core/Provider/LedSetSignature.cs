using System;
using System.Collections.Generic;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a compact fingerprint of the set of LEDs a device has.
/// </summary>
/// <remarks>
/// It optionally includes the keys the SDK addresses them with.
/// If a device returns with a different signature it is replaced instead of being reused.
/// Signatures are only compared within a process. The hash of a key can differ between processes.
/// </remarks>
public readonly record struct LedSetSignature
{
    #region Properties & Fields

    /// <summary>
    /// Gets the number of LEDs.
    /// </summary>
    public int Count { get; }

    /// <summary>
    /// Gets the hash of the LED ids and their keys.
    /// </summary>
    /// <remarks>
    /// It does not depend on their order.
    /// </remarks>
    public ulong Hash { get; }

    #endregion

    #region Constructors

    private LedSetSignature(int count, ulong hash)
    {
        this.Count = count;
        this.Hash = hash;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates the signature of the specified LEDs.
    /// </summary>
    /// <param name="ids">The ids of the LEDs.</param>
    /// <returns>The signature of the LEDs.</returns>
    public static LedSetSignature From(params ReadOnlySpan<LedId> ids)
    {
        // A sum of well mixed values does not depend on the order
        ulong hash = 0;
        foreach (LedId id in ids)
            hash += Mix((ulong)(uint)id);

        return new LedSetSignature(ids.Length, hash);
    }

    /// <summary>
    /// Creates the signature of the LEDs of the specified mapping, including the keys the SDK addresses them with.
    /// </summary>
    /// <remarks>
    /// A device whose LEDs got other keys gets another signature. It is replaced instead of being written with the old keys.
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys.</typeparam>
    /// <param name="mapping">The LEDs and their keys.</param>
    /// <returns>The signature of the LEDs and their keys.</returns>
    public static LedSetSignature From<TKey>(LedMapping<TKey> mapping)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(mapping);

        // The key is mixed in with its id, so the same keys on other LEDs give another signature
        ulong hash = 0;
        foreach ((LedId id, TKey key) in mapping)
            hash += Mix(((ulong)(uint)id << 32) | (uint)EqualityComparer<TKey>.Default.GetHashCode(key));

        return new LedSetSignature(mapping.Count, hash);
    }

    // Splitmix64 finalizer
    private static ulong Mix(ulong value)
    {
        value += 0x9E3779B97F4A7C15;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
        return value ^ (value >> 31);
    }

    /// <inheritdoc />
    public override string ToString() => $"{Count}:{Hash:X16}";

    #endregion
}
