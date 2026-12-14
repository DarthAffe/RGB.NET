using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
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
    /// Gets the version of the device firmware, see <see cref="PicoPiRGBDeviceInfo.Version"/>.
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// Gets the channel of the device, numbered from 1.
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
    /// Gets the connection the channel is written through.
    /// </summary>
    internal PicoPiConnection Connection { get; }

    #endregion

    #region Constructors

    internal PicoPiDeviceDescriptor(string provider, HidDeviceDefinition<object?> definition, PicoPiConnection connection, int channel, int ledCount, int pin)
        : base(new DeviceId(provider, $"{connection.BoardId}:{channel}"), definition.DeviceType, "RGB.NET", definition.Model)
    {
        this.BoardId = connection.BoardId;
        this.Version = connection.FirmwareVersion;
        this.Channel = channel;
        this.LedCount = ledCount;
        this.Pin = pin;
        this.Connection = connection;
        UsbId = definition.UsbId;

        LedSignature = LedSetSignature.From([.. GetLedIds(ledCount)]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the LEDs of a channel with the specified number of LEDs, in the order of their offset.
    /// </summary>
    /// <remarks>
    /// LEDs after the stripe ids do not get one.
    /// </remarks>
    /// <param name="ledCount">The number of leds of the channel.</param>
    /// <returns>The ids of the mapped leds.</returns>
    internal static IEnumerable<LedId> GetLedIds(int ledCount)
    {
        for (int i = 0; i < ledCount; i++)
            if (LedMappings.StripeMapping.TryGetValue(i, out LedId id))
                yield return id;
    }

    #endregion
}
