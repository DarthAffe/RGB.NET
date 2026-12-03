using System;
using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Novation;

/// <summary>
/// Represents the LEDs of a launchpad and the MIDI messages they are set with.
/// </summary>
internal sealed class LaunchpadLayout
{
    #region Properties & Fields

    /// <summary>
    /// Gets the LEDs with their position in the grid of buttons.
    /// </summary>
    public ImmutableArray<(LedId id, NovationLedKey key, int x, int y)> Leds { get; }

    /// <summary>
    /// Gets the mapping of the LEDs to their keys.
    /// </summary>
    public LedMapping<NovationLedKey> Mapping { get; }

    /// <summary>
    /// Gets the signature of the LEDs.
    /// </summary>
    public LedSetSignature Signature { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LaunchpadLayout"/> class.
    /// </summary>
    /// <param name="leds">The LEDs with the status byte and the number of their message and their position in the grid of buttons.</param>
    public LaunchpadLayout(ReadOnlySpan<(LedId id, byte status, byte number, int x, int y)> leds)
    {
        ImmutableArray<(LedId id, NovationLedKey key, int x, int y)>.Builder builder = ImmutableArray.CreateBuilder<(LedId id, NovationLedKey key, int x, int y)>(leds.Length);
        LedMapping<NovationLedKey> mapping = new();
        LedId[] ids = new LedId[leds.Length];

        for (int i = 0; i < leds.Length; i++)
        {
            (LedId id, byte status, byte number, int x, int y) = leds[i];
            NovationLedKey key = new(status, number);

            builder.Add((id, key, x, y));
            mapping.Add(id, key);
            ids[i] = id;
        }

        this.Leds = builder.MoveToImmutable();
        this.Mapping = mapping.Freeze();
        this.Signature = LedSetSignature.From(ids);
    }

    #endregion
}
