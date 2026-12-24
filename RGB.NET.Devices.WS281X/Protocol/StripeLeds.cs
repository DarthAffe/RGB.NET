using System;
using System.Collections.Generic;
using System.Linq;
using RGB.NET.Core;

// Shared with RGB.NET.Devices.PicoPi like the protocol
#if RGBNET_PICOPI
namespace RGB.NET.Devices.PicoPi.Protocol;
#else
namespace RGB.NET.Devices.WS281X.Protocol;
#endif

/// <summary>
/// Represents the LEDs of a channel of the firmware, a stripe numbered from <see cref="LedId.LedStripe1"/>.
/// </summary>
internal static class StripeLeds
{
    #region Constants

    /// <summary>
    /// The highest number of LEDs of a channel that get an id, limited by the stripe <see cref="LedId"/>s.
    /// </summary>
    internal const int MAX_LEDS = (LedId.LedStripe2048 - LedId.LedStripe1) + 1;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the ids of the LEDs of a channel in the order of their index.
    /// </summary>
    /// <param name="ledCount">The number of LEDs of the channel. LEDs after <see cref="MAX_LEDS"/> do not get an id.</param>
    /// <returns>The ids of the LEDs.</returns>
    internal static IEnumerable<LedId> GetIds(int ledCount) => Enumerable.Range(0, Math.Min(ledCount, MAX_LEDS)).Select(x => LedId.LedStripe1 + x);

    /// <summary>
    /// Adds the LEDs of a channel in a row.
    /// </summary>
    /// <param name="leds">The builder to add the LEDs to.</param>
    /// <param name="ledCount">The number of LEDs of the channel.</param>
    internal static void Add(LedCollection.Builder leds, int ledCount)
    {
        int position = 0;
        foreach (LedId id in GetIds(ledCount))
            leds.Add(id, new Point(position++ * 10, 0), new Size(10, 10));
    }

    /// <summary>
    /// Gets the index of the specified LED on its channel.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <param name="ledCount">The number of LEDs of the channel.</param>
    /// <param name="index">The index of the LED.</param>
    /// <returns><c>true</c> if the LED is on the channel; otherwise, <c>false</c>.</returns>
    internal static bool TryGetIndex(LedId id, int ledCount, out int index)
    {
        index = id - LedId.LedStripe1;
        return (index >= 0) && (index < Math.Min(ledCount, MAX_LEDS));
    }

    #endregion
}
