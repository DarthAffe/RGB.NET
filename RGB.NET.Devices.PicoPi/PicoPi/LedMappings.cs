using RGB.NET.Core;
using RGB.NET.Devices.PicoPi.Protocol;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Contains mappings for <see cref="LedId"/> to the buffer-offset.
/// </summary>
public static class LedMappings
{
    #region Constants

    /// <summary>
    /// The highest number of LEDs of a channel that get an id, limited by the stripe <see cref="LedId"/>s. It is the most the firmware supports.
    /// </summary>
    public const int MAX_LEDS_PER_CHANNEL = StripeLeds.MAX_LEDS;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the mapping of the LEDs of a channel.
    /// </summary>
    public static LedMapping<int> StripeMapping { get; } = CreateStripeMapping();

    #endregion

    #region Methods

    private static LedMapping<int> CreateStripeMapping()
    {
        LedMapping<int> mapping = [];
        for (int i = 0; i < MAX_LEDS_PER_CHANNEL; i++)
            mapping.Add(LedId.LedStripe1 + i, i);

        return mapping.Freeze();
    }

    #endregion
}
