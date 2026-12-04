using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents a channel of an entertainment configuration and where it is in the entertainment area.
/// </summary>
/// <param name="Id">The id of the channel.</param>
/// <param name="X">The position from left (-1) to right (1).</param>
/// <param name="Y">The position from the back (-1) to the front (1), the front is where the screen is.</param>
/// <param name="Z">The position from the floor (-1) to the ceiling (1).</param>
internal sealed record PhilipsHueChannel(byte Id, float X, float Y, float Z)
{
    #region Constants

    // The area is 200 x 200 plus the size of a LED, like a room seen from above with the screen at the top
    internal const float SCALE = 100;
    internal const float SIZE = 20;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the location of the LED of the channel.
    /// </summary>
    internal Point Location => new((Math.Clamp(X, -1, 1) + 1) * SCALE, (1 - Math.Clamp(Y, -1, 1)) * SCALE);

    #endregion

    #region Methods

    /// <summary>
    /// Gets the channels of the specified entertainment configuration ordered by their id.
    /// </summary>
    /// <param name="channels">The channels the bridge returned.</param>
    /// <returns>The channels, without those whose id does not fit the stream or is there twice.</returns>
    internal static ImmutableArray<PhilipsHueChannel> FromResources(IEnumerable<PhilipsHueChannelResource>? channels)
        => [.. (channels ?? [])
               .Where(x => x.ChannelId is >= byte.MinValue and <= byte.MaxValue)
               .DistinctBy(x => x.ChannelId)
               .OrderBy(x => x.ChannelId)
               .Select(x => new PhilipsHueChannel((byte)x.ChannelId, x.Position?.X ?? 0, x.Position?.Y ?? 0, x.Position?.Z ?? 0))];

    #endregion
}
