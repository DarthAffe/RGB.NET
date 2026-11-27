using System;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a compact fingerprint of the set of LEDs a device has.
/// If a device returns with a different signature it's replaced instead of being reused.
/// </summary>
public readonly record struct LedSetSignature
{
    #region Properties & Fields

    /// <summary>
    /// Gets the number of LEDs.
    /// </summary>
    public int Count { get; }

    /// <summary>
    /// Gets the hash of the LED ids. It doesn't depend on their order.
    /// </summary>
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
        // a sum of well mixed values doesn't depend on the order and is the same in every process
        ulong hash = 0;
        foreach (LedId id in ids)
            hash += Mix((ulong)(uint)id);

        return new LedSetSignature(ids.Length, hash);
    }

    // splitmix64 finalizer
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
