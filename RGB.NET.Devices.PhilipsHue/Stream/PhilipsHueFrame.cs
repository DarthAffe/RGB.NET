using System;
using System.Text;
using RGB.NET.Core;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents the colors of the channels of an entertainment configuration, sent as HueStream messages version 2.
/// </summary>
/// <remarks>
/// A message has a header with the id of the configuration and up to 20 channels. Every channel is its id followed by red, green and blue as 16 bit big endian.
/// </remarks>
internal sealed class PhilipsHueFrame
{
    #region Constants

    internal const int HEADER_SIZE = 52;
    internal const int CHANNEL_SIZE = 7;

    /// <summary>
    /// The number of channels a message can have.
    /// </summary>
    internal const int MAX_CHANNELS_PER_MESSAGE = 20;

    internal const int SEQUENCE_OFFSET = 11;
    internal const int COLOR_SPACE_OFFSET = 14;
    internal const int CONFIGURATION_ID_OFFSET = 16;
    internal const int CONFIGURATION_ID_LENGTH = 36;

    internal const byte COLOR_SPACE_RGB = 0x00;

    private static ReadOnlySpan<byte> PROTOCOL_NAME => "HueStream"u8;
    private static ReadOnlySpan<byte> VERSION => [0x02, 0x00];

    #endregion

    #region Properties & Fields

    private readonly byte[][] _messages;
    private byte _sequence;

    /// <summary>
    /// Gets the messages of the frame.
    /// </summary>
    internal ReadOnlySpan<byte[]> Messages => _messages;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PhilipsHueFrame"/> class, all channels black.
    /// </summary>
    /// <param name="configurationId">The id of the entertainment configuration, a GUID with 36 characters in lower case.</param>
    /// <param name="channelIds">The ids of the channels, in the order of their index.</param>
    internal PhilipsHueFrame(string configurationId, ReadOnlySpan<byte> channelIds)
    {
        if (configurationId.Length != CONFIGURATION_ID_LENGTH) throw new ArgumentException("The id of the entertainment configuration needs to have 36 characters.", nameof(configurationId));

        _messages = new byte[(channelIds.Length + (MAX_CHANNELS_PER_MESSAGE - 1)) / MAX_CHANNELS_PER_MESSAGE][];
        for (int i = 0; i < _messages.Length; i++)
        {
            int start = i * MAX_CHANNELS_PER_MESSAGE;
            int count = Math.Min(MAX_CHANNELS_PER_MESSAGE, channelIds.Length - start);

            byte[] message = new byte[HEADER_SIZE + (count * CHANNEL_SIZE)];
            PROTOCOL_NAME.CopyTo(message);
            VERSION.CopyTo(message.AsSpan(PROTOCOL_NAME.Length));
            message[COLOR_SPACE_OFFSET] = COLOR_SPACE_RGB;
            Encoding.ASCII.GetBytes(configurationId, message.AsSpan(CONFIGURATION_ID_OFFSET, CONFIGURATION_ID_LENGTH));

            for (int j = 0; j < count; j++)
                message[HEADER_SIZE + (j * CHANNEL_SIZE)] = channelIds[start + j];

            _messages[i] = message;
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the color of the channel at the specified index.
    /// </summary>
    /// <param name="index">The index of the channel.</param>
    /// <param name="color">The color.</param>
    internal void SetColor(int index, Color color)
    {
        Span<byte> data = _messages[index / MAX_CHANNELS_PER_MESSAGE].AsSpan(HEADER_SIZE + ((index % MAX_CHANNELS_PER_MESSAGE) * CHANNEL_SIZE) + 1, CHANNEL_SIZE - 1);
        WriteComponent(data, color.R);
        WriteComponent(data[2..], color.G);
        WriteComponent(data[4..], color.B);
    }

    /// <summary>
    /// Sends all messages of the frame.
    /// </summary>
    /// <param name="stream">The session the messages are sent through.</param>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <exception cref="Org.BouncyCastle.Tls.TlsException">The session failed.</exception>
    /// <exception cref="System.Net.Sockets.SocketException">A message could not be sent.</exception>
    internal void Send(PhilipsHueStream stream)
    {
        foreach (byte[] message in _messages)
        {
            // The bridge ignores the sequence, it is counted anyway
            message[SEQUENCE_OFFSET] = _sequence++;
            stream.Send(message);
        }
    }

    private static void WriteComponent(Span<byte> data, float value)
    {
        ushort component = (ushort)((Math.Clamp(value, 0, 1) * ushort.MaxValue) + 0.5f);
        data[0] = (byte)(component >> 8);
        data[1] = (byte)component;
    }

    #endregion
}
