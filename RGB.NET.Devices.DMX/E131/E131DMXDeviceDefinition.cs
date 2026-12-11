// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Devices.DMX.E131;

/// <summary>
/// Represents the configuration of a device controlled through E1.31 (sACN).
/// </summary>
/// <remarks>
/// Several devices can share a universe, as long as they do not share channels. A universe is sent as one packet with all its devices.
/// </remarks>
/// <param name="hostname">The host name or IP address of the receiver.</param>
public sealed class E131DMXDeviceDefinition(string hostname)
{
    #region Constants

    /// <summary>
    /// The port E1.31-receivers listen on by default.
    /// </summary>
    public const int DEFAULT_PORT = 5568;

    /// <summary>
    /// The highest universe.
    /// </summary>
    public const int MAX_UNIVERSE = 63999;

    private static readonly Func<Color, byte> RED = color => color.R8;
    private static readonly Func<Color, byte> GREEN = color => color.G8;
    private static readonly Func<Color, byte> BLUE = color => color.B8;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IP address of the receiver.
    /// </summary>
    public string Hostname { get; } = hostname;

    /// <summary>
    /// Gets the port the receiver listens on.
    /// </summary>
    public int Port { get; init; } = DEFAULT_PORT;

    /// <summary>
    /// Gets the universe of the device, from 1 to <see cref="MAX_UNIVERSE"/>.
    /// </summary>
    public int Universe { get; init; } = 1;

    /// <summary>
    /// Gets the <see cref="RGBDeviceType" /> of the device.
    /// </summary>
    public RGBDeviceType DeviceType { get; init; } = RGBDeviceType.Unknown;

    /// <summary>
    /// Gets the manufacturer of the device.
    /// </summary>
    public string Manufacturer { get; init; } = "Unknown";

    /// <summary>
    /// Gets the model of the device.
    /// </summary>
    public string Model { get; init; } = "Generic DMX-Device";

    private readonly List<E131Led> _leds = [];
    /// <summary>
    /// Gets the LEDs of the device in the order they were added.
    /// </summary>
    internal IReadOnlyList<E131Led> Leds => _leds;

    #endregion

    #region Methods

    /// <summary>
    /// Adds a LED to the device.
    /// </summary>
    /// <remarks>
    /// A LED that was already added is replaced.
    /// </remarks>
    /// <param name="id">The id of the LED.</param>
    /// <param name="channels">The channels of the LED from 0 to 511, channel 0 being the first DMX channel, and the functions getting their value from the color of the LED.</param>
    /// <exception cref="ArgumentException">The id is <see cref="LedId.Invalid"/>, no channel is specified, a channel is outside of the universe or a function is <c>null</c>.</exception>
    public void AddLed(LedId id, params ReadOnlySpan<(int channel, Func<Color, byte> getValue)> channels)
    {
        if (id == LedId.Invalid) throw new ArgumentException($"A LED cannot have the id {nameof(LedId.Invalid)}.", nameof(id));
        if (channels.IsEmpty) throw new ArgumentException("A LED needs at least one channel.", nameof(channels));

        ImmutableArray<E131Channel>.Builder mappings = ImmutableArray.CreateBuilder<E131Channel>(channels.Length);
        foreach ((int channel, Func<Color, byte> getValue) in channels)
        {
            if ((channel < 0) || (channel >= E131Packet.CHANNEL_COUNT)) throw new ArgumentOutOfRangeException(nameof(channels), channel, $"Channels need to be between 0 and {E131Packet.CHANNEL_COUNT - 1}.");
            if (getValue == null) throw new ArgumentException("The function getting the value of a channel cannot be null.", nameof(channels));

            mappings.Add(new E131Channel(channel, getValue));
        }

        E131Led led = new(id, mappings.MoveToImmutable());
        int index = _leds.FindIndex(x => x.Id == id);
        if (index >= 0)
            _leds[index] = led;
        else
            _leds.Add(led);
    }

    /// <summary>
    /// Adds a LED with a channel for red, green and blue to the device.
    /// </summary>
    /// <remarks>
    /// A LED that was already added is replaced.
    /// </remarks>
    /// <param name="id">The id of the LED.</param>
    /// <param name="redChannel">The channel of red from 0 to 511, channel 0 being the first DMX channel.</param>
    /// <param name="greenChannel">The channel of green from 0 to 511.</param>
    /// <param name="blueChannel">The channel of blue from 0 to 511.</param>
    /// <exception cref="ArgumentException">The id is <see cref="LedId.Invalid"/> or a channel is outside of the universe.</exception>
    public void AddLed(LedId id, int redChannel, int greenChannel, int blueChannel)
        => AddLed(id, (redChannel, RED), (greenChannel, GREEN), (blueChannel, BLUE));

    /// <summary>
    /// Checks the configuration.
    /// </summary>
    /// <returns>The first problem of the configuration or <c>null</c> if it is valid.</returns>
    internal OptionsProblem? GetProblem()
    {
        if (string.IsNullOrWhiteSpace(Hostname) || (Uri.CheckHostName(Hostname) == UriHostNameType.Unknown)) return Invalid(nameof(Hostname), $"'{Hostname}' is not a host name or IP address.");
        if ((Port <= 0) || (Port > ushort.MaxValue)) return Invalid(nameof(Port), $"The port {Port} of '{Hostname}' is invalid.");
        if ((Universe < 1) || (Universe > MAX_UNIVERSE)) return Invalid(nameof(Universe), $"The universe {Universe} of '{Hostname}' needs to be between 1 and {MAX_UNIVERSE}.");
        if (Manufacturer == null) return Invalid(nameof(Manufacturer), $"The {nameof(Manufacturer)} of the device at '{Hostname}' cannot be null.");
        if (Model == null) return Invalid(nameof(Model), $"The {nameof(Model)} of the device at '{Hostname}' cannot be null.");
        if (_leds.Count == 0) return Invalid(nameof(Leds), $"The device '{Model}' at '{Hostname}' has no LEDs.");

        // A channel has one value, only one of the LEDs would show
        HashSet<int> channels = [];
        foreach (E131Led led in _leds)
            foreach (E131Channel channel in led.Channels)
                if (!channels.Add(channel.Channel))
                    return Invalid(nameof(Leds), $"The device '{Model}' at '{Hostname}' uses the channel {channel.Channel} twice.");

        return null;
    }

    private OptionsProblem Invalid(string property, string message) => new(this, property, message);

    #endregion
}

/// <summary>
/// Represents a LED of a <see cref="E131DMXDeviceDefinition"/>.
/// </summary>
/// <param name="Id">The id of the LED.</param>
/// <param name="Channels">The channels of the LED.</param>
internal sealed record E131Led(LedId Id, ImmutableArray<E131Channel> Channels);

/// <summary>
/// Represents a channel of a LED.
/// </summary>
/// <param name="Channel">The channel from 0 to 511.</param>
/// <param name="GetValue">The function getting the value of the channel from the color of the LED.</param>
internal readonly record struct E131Channel(int Channel, Func<Color, byte> GetValue);
