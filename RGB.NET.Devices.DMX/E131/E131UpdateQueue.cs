using System;
using System.Collections.Immutable;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DMX.E131;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the channels of a E1.31-device into the packet of its universe.
/// </summary>
/// <remarks>
/// The packet is sent by the provider once all devices of the universe are written, see <see cref="DMXDeviceProvider"/>.
/// </remarks>
internal sealed class E131UpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly E131Universe _universe;
    private readonly ImmutableArray<E131Led> _leds;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="E131UpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop of the universe.</param>
    /// <param name="universe">The universe the device belongs to.</param>
    /// <param name="leds">The LEDs of the device, the keys are their indices.</param>
    internal E131UpdateQueue(DeviceUpdateLoop loop, E131Universe universe, ImmutableArray<E131Led> leds)
        : base(loop)
    {
        this._universe = universe;
        this._leds = leds;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        Span<byte> channels = _universe.Channels;
        foreach (LedUpdate<int> update in batch.Changed)
            foreach (E131Channel channel in _leds[update.Key].Channels)
                channels[channel.Channel] = channel.GetValue(update.Color);

        return UpdateResult.Ok;
    }

    #endregion
}
