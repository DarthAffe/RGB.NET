using System;
using System.Buffers;
using System.Buffers.Text;
using System.Text.Json;

namespace RGB.NET.Devices.DynamicLighting;

/// <summary>
/// Contains the constants of the protocol of the proxy and writes the messages the provider sends.
/// </summary>
/// <remarks>
/// Every message is one JSON object on one line, see PROTOCOL.md of the proxy.
/// </remarks>
internal static class ProxyProtocol
{
    #region Constants

    /// <summary>
    /// The version of the protocol the provider speaks.
    /// </summary>
    public const int VERSION = 1;

    /// <summary>
    /// The longest line the proxy sends or takes, without its line end.
    /// </summary>
    public const int MAX_LINE_LENGTH = 1024 * 1024;

    private const int MAX_HANDLE_LENGTH = 11; // int.MinValue

    private static ReadOnlySpan<byte> COLORS_START => """{"type":"colors","device":"""u8;
    private static ReadOnlySpan<byte> COLORS_MIDDLE => ",\"colors\":\""u8;
    private static ReadOnlySpan<byte> COLORS_END => "\"}\n"u8;
    private static ReadOnlySpan<byte> HEX_DIGITS => "0123456789ABCDEF"u8;

    #endregion

    #region Methods

    /// <summary>
    /// Creates the 'hello' that starts a session.
    /// </summary>
    /// <param name="clientName">The name of the client shown to the user and to other clients.</param>
    /// <returns>The line.</returns>
    public static byte[] CreateHello(string clientName)
        => Create("hello", writer =>
                           {
                               writer.WriteNumber("protocol", VERSION);
                               writer.WriteString("client", clientName);
                           });

    /// <summary>
    /// Creates a 'claim' of the specified device.
    /// </summary>
    /// <param name="device">The handle of the device.</param>
    /// <returns>The line.</returns>
    public static byte[] CreateClaim(int device) => Create("claim", writer => writer.WriteNumber("device", device));

    /// <summary>
    /// Creates a 'release' of the specified device.
    /// </summary>
    /// <param name="device">The handle of the device.</param>
    /// <returns>The line.</returns>
    public static byte[] CreateRelease(int device) => Create("release", writer => writer.WriteNumber("device", device));

    private static byte[] Create(string type, Action<Utf8JsonWriter> writeFields)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", type);
            writeFields(writer);
            writer.WriteEndObject();
        }

        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Gets the length of the buffer a 'colors' line of a device with the specified number of lamps needs.
    /// </summary>
    /// <param name="lampCount">The number of lamps.</param>
    /// <returns>The length of the buffer.</returns>
    public static int GetColorsLength(int lampCount) => COLORS_START.Length + MAX_HANDLE_LENGTH + COLORS_MIDDLE.Length + (lampCount * 6) + COLORS_END.Length;

    /// <summary>
    /// Writes a 'colors' line, without allocating.
    /// </summary>
    /// <param name="line">The buffer, at least <see cref="GetColorsLength"/> long.</param>
    /// <param name="device">The handle of the device.</param>
    /// <param name="rgb">Red, green and blue of every lamp in index order.</param>
    /// <returns>The length of the line.</returns>
    public static int WriteColors(Span<byte> line, int device, ReadOnlySpan<byte> rgb)
    {
        COLORS_START.CopyTo(line);
        int length = COLORS_START.Length;

        Utf8Formatter.TryFormat(device, line[length..], out int written);
        length += written;

        COLORS_MIDDLE.CopyTo(line[length..]);
        length += COLORS_MIDDLE.Length;

        ReadOnlySpan<byte> digits = HEX_DIGITS;
        Span<byte> hex = line.Slice(length, rgb.Length * 2);
        for (int i = 0; i < rgb.Length; i++)
        {
            hex[i * 2] = digits[rgb[i] >> 4];
            hex[(i * 2) + 1] = digits[rgb[i] & 0x0F];
        }

        length += hex.Length;

        COLORS_END.CopyTo(line[length..]);
        return length + COLORS_END.Length;
    }

    #endregion
}
