using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents the description of one channel of a Pico.
/// </summary>
/// <remarks>
/// Every channel with leds is its own device. The id of the board and the channel are the hardware key.
/// </remarks>
public sealed record PicoPiDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the id of the board, see <see cref="PicoPiRGBDeviceInfo.Id"/>.
    /// </summary>
    public string BoardId { get; }

    /// <summary>
    /// Gets the version of the device firmware.
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// Gets the channel of the device.
    /// </summary>
    public int Channel { get; }

    /// <summary>
    /// Gets the amount of LEDs on the channel.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets the pin the channel is using.
    /// </summary>
    public int Pin { get; }

    /// <summary>
    /// Gets the mapping of the leds to their offset on the channel.
    /// </summary>
    public LedMapping<int> LedMapping { get; }

    /// <summary>
    /// Gets the connection the channel is written through.
    /// </summary>
    internal PicoPiConnection Connection { get; }

    #endregion

    #region Constructors

    internal PicoPiDeviceDescriptor(string provider, HidDeviceDefinition<PicoPiDeviceData> definition, PicoPiConnection connection, int channel, int ledCount, int pin)
        : base(new DeviceId(provider, $"{connection.Info.Id}:{channel}"), definition.DeviceType, "RGB.NET", definition.Model)
    {
        this.BoardId = connection.Info.Id;
        this.Version = connection.Info.Version;
        this.Channel = channel;
        this.LedCount = ledCount;
        this.Pin = pin;
        this.LedMapping = definition.ProviderData.LedMapping;
        this.Connection = connection;

        // a channel configured with another led count gets a new device
        LedSignature = LedSetSignature.From([.. GetLedIds(LedMapping, ledCount)]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the leds of a channel with the specified number of leds, in the order of their offset.
    /// </summary>
    /// <param name="ledMapping">The mapping of the leds to their offset.</param>
    /// <param name="ledCount">The number of leds of the channel.</param>
    /// <returns>The ids of the mapped leds.</returns>
    internal static IEnumerable<LedId> GetLedIds(LedMapping<int> ledMapping, int ledCount)
    {
        for (int i = 0; i < ledCount; i++)
            if (ledMapping.TryGetValue(i, out LedId id))
                yield return id;
    }

    #endregion
}
