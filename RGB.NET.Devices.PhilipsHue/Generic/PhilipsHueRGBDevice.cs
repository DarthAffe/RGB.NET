using System;
using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc cref="RGBDevice{PhilipsHueRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents an entertainment configuration of a bridge.
/// </summary>
/// <remarks>
/// Every channel is a LED, <see cref="LedId.Custom1"/> is the channel with the id 0.
/// The LEDs are circles placed like the lights in the entertainment area in the Hue app, seen from above with the screen at the top.
/// </remarks>
public sealed class PhilipsHueRGBDevice : RGBDevice<PhilipsHueRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly ImmutableArray<PhilipsHueChannel> _channels;

    // The index of the channel in the stream by the id of the channel, -1 if there is none
    private readonly int[] _indices = new int[byte.MaxValue + 1];

    #endregion

    #region Constructors

    internal PhilipsHueRGBDevice(PhilipsHueDeviceDescriptor descriptor, string deviceName, PhilipsHueUpdateQueue queue)
        : base(descriptor.Id, new PhilipsHueRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._channels = descriptor.Channels;

        _indices.AsSpan().Fill(-1);
        for (int i = 0; i < _channels.Length; i++)
            _indices[_channels[i].Id] = i;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach (PhilipsHueChannel channel in _channels)
        {
            Led led = leds.Add(LedId.Custom1 + channel.Id, channel.Location, new Size(PhilipsHueChannel.SIZE));
            led.Shape = Shape.Circle;
        }
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key)
    {
        int channelId = id - LedId.Custom1;
        key = channelId is >= 0 and <= byte.MaxValue ? _indices[channelId] : -1;
        return key >= 0;
    }

    #endregion
}
