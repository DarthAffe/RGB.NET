using RGB.NET.Core;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Contains mappings for <see cref="LedId"/> to the buffer-offset.
/// </summary>
public static class LedMappings
{
    #region Constants

    /// <summary>
    /// The highest number of LEDs a channel can have. The firmware reports the count as one byte.
    /// </summary>
    public const int MAX_LEDS_PER_CHANNEL = byte.MaxValue;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the default offset-mapping.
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
