// ReSharper disable MemberCanBePrivate.Global
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using HidSharp;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents a SDK to access devices based on a Raspberry Pi Pico.
/// </summary>
/// <remarks>
/// It's not thread-safe, calls have to be made one after another.
/// </remarks>
public sealed class PicoPiSDK : IDisposable
{
    #region Constants

    private const byte COMMAND_CHANNEL_COUNT = 0x01;
    private const byte COMMAND_LEDCOUNTS = 0x0A;
    private const byte COMMAND_PINS = 0x0B;
    private const byte COMMAND_ID = 0x0E;
    private const byte COMMAND_VERSION = 0x0F;
    private const byte COMMAND_UPDATE = 0x01;
    private const byte COMMAND_UPDATE_BULK = 0x02;

    private const int ID_LENGTH = 8;
    private const int HID_HEADER_LENGTH = 4;
    private const int BULK_HEADER_LENGTH = 2;
    private const int BULK_COMMAND_HEADER_LENGTH = 3;
    private const int TIMEOUT = 1000;

    /// <summary>
    /// The number of bytes of led data sent with one HID-report.
    /// </summary>
    public const int HID_OFFSET_MULTIPLIER = 60;

    #endregion

    #region Properties & Fields

    private readonly Stream _hidStream;
    private readonly IPicoPiBulkEndpoint? _bulkEndpoint;

    private readonly byte[] _hidSendBuffer;
    private readonly byte[] _bulkSendBuffer;

    private int _bulkTransferLength;

    /// <summary>
    /// Gets if updates via the Bulk-Endpoint are possible.
    /// </summary>
    public bool IsBulkSupported => _bulkEndpoint != null;

    /// <summary>
    /// Gets the Id of the device.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the version of the device firmware.
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// Gets a collection of channels, led counts and pins that are available on this device.
    /// </summary>
    public IReadOnlyList<(int channel, int ledCount, int pin)> Channels { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiSDK" /> class.
    /// </summary>
    /// <param name="device">The underlying hid device.</param>
    public PicoPiSDK(HidDevice device)
        : this(device, null, true)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiSDK" /> class for a device that already reported its firmware info.
    /// </summary>
    /// <param name="device">The underlying hid device.</param>
    /// <param name="info">The firmware info of the device. If <c>null</c> it's read from the device.</param>
    /// <param name="loadBulk">A value indicating whether the bulk-endpoint is opened.</param>
    internal PicoPiSDK(HidDevice device, PicoPiFirmwareInfo? info, bool loadBulk)
        : this((device ?? throw new ArgumentNullException(nameof(device))).GetMaxInputReportLength(), device.GetMaxOutputReportLength(), OpenStream(device), info,
               () => loadBulk ? PicoPiLibUsbEndpoint.TryOpen(device) : null)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiSDK" /> class using the specified HID-stream.
    /// </summary>
    /// <param name="inputReportLength">The length of the input reports of the device, including the report id.</param>
    /// <param name="outputReportLength">The length of the output reports of the device, including the report id.</param>
    /// <param name="hidStream">The opened HID-stream. It's owned by the SDK.</param>
    /// <param name="info">The firmware info of the device. If <c>null</c> it's read from the stream.</param>
    /// <param name="openBulkEndpoint">The function opening the bulk-endpoint, returning <c>null</c> if bulk isn't supported.</param>
    internal PicoPiSDK(int inputReportLength, int outputReportLength, Stream hidStream, PicoPiFirmwareInfo? info, Func<IPicoPiBulkEndpoint?> openBulkEndpoint)
    {
        this._hidStream = hidStream;

        try
        {
            info ??= ReadFirmwareInfo(hidStream, inputReportLength);
            _bulkEndpoint = openBulkEndpoint();
        }
        catch
        {
            hidStream.Dispose();
            throw;
        }

        Id = info.Id;
        Version = info.Version;
        Channels = new ReadOnlyCollection<(int channel, int ledCount, int pin)>([.. info.Channels]);

        _hidSendBuffer = new byte[outputReportLength - 1];
        _bulkSendBuffer = new byte[(Channels.Sum(c => c.ledCount + 1) * 3) + 5];
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the HID-stream of the specified device with the timeouts used by the SDK.
    /// </summary>
    /// <param name="device">The device to open.</param>
    /// <returns>The opened stream.</returns>
    internal static HidStream OpenStream(HidDevice device)
    {
        HidStream stream = device.Open();
        stream.ReadTimeout = TIMEOUT;
        stream.WriteTimeout = TIMEOUT;
        return stream;
    }

    /// <summary>
    /// Asks the firmware for its id, version and channels.
    /// </summary>
    /// <param name="stream">The opened HID-stream of the device.</param>
    /// <param name="inputReportLength">The length of the input reports of the device, including the report id.</param>
    /// <returns>The firmware info.</returns>
    /// <exception cref="IOException">The device didn't answer or the answer is too short.</exception>
    internal static PicoPiFirmwareInfo ReadFirmwareInfo(Stream stream, int inputReportLength)
    {
        byte[] report = new byte[Math.Max(inputReportLength, ID_LENGTH + 1)];

        Request(stream, report, COMMAND_ID, ID_LENGTH);
        string id = Convert.ToHexString(report.AsSpan(1, ID_LENGTH));

        int version = Request(stream, report, COMMAND_VERSION);
        int channelCount = Request(stream, report, COMMAND_CHANNEL_COUNT);

        List<(int channel, int ledCount, int pin)> channels = new(channelCount);
        for (int i = 1; i <= channelCount; i++)
        {
            int ledCount = Request(stream, report, (byte)((i << 4) | COMMAND_LEDCOUNTS));
            int pin = Request(stream, report, (byte)((i << 4) | COMMAND_PINS));
            channels.Add((i, ledCount, pin));
        }

        return new PicoPiFirmwareInfo(id, version, channels);
    }

    private static int Request(Stream stream, byte[] report, byte command, int length = 1)
    {
        byte[] request = [0x00, command];
        stream.Write(request, 0, request.Length);

        int read = stream.Read(report, 0, report.Length);
        if (read < (length + 1)) throw new IOException($"The device sent an answer that's too short for the command 0x{command:X2}.");

        return report[1];
    }

    /// <summary>
    /// Configures the amount of leds to update on the specified channels.
    /// </summary>
    /// <remarks>This is a configuration function. The value is persistent on the device.</remarks>
    /// <param name="ledCounts">The values to set on the device.</param>
    public void SetLedCounts(params (int channel, int ledCount)[] ledCounts)
    {
        byte[] data = new byte[Channels.Count + 2];
        data[1] = COMMAND_LEDCOUNTS;
        foreach ((int channel, int ledCount, _) in Channels)
            data[channel + 1] = (byte)ledCount;

        foreach ((int channel, int ledCount) in ledCounts)
            data[channel + 1] = (byte)ledCount;

        _hidStream.Write(data, 0, data.Length);
    }

    /// <summary>
    /// Configures the pins used by the specified channels.
    /// </summary>
    /// <remarks>This is a configuration function. The value is persistent on the device.</remarks>
    /// <param name="pins">T values to set on the device.</param>
    public void SetPins(params (int channel, int pin)[] pins)
    {
        byte[] data = new byte[Channels.Count + 2];
        data[1] = COMMAND_PINS;
        foreach ((int channel, _, int pin) in Channels)
            data[channel + 1] = (byte)pin;

        foreach ((int channel, int pin) in pins)
            data[channel + 1] = (byte)pin;

        _hidStream.Write(data, 0, data.Length);
    }

    /// <summary>
    /// Sends a update to the device using the HID-endpoint and fragments the data if needed.
    /// </summary>
    /// <param name="buffer">The data to send.</param>
    /// <param name="channel">The channel to update.</param>
    public void SendHidUpdate(ReadOnlySpan<byte> buffer, int channel)
    {
        int chunks = buffer.Length / HID_OFFSET_MULTIPLIER;
        if ((chunks * HID_OFFSET_MULTIPLIER) < buffer.Length) chunks++;
        for (int i = 0; i < chunks; i++)
        {
            int offset = i * HID_OFFSET_MULTIPLIER;
            int length = Math.Min(buffer.Length - offset, HID_OFFSET_MULTIPLIER);
            bool update = i == (chunks - 1);
            SendHidUpdate(buffer.Slice(offset, length), channel, i, update);
        }
    }

    /// <summary>
    /// Sends a update to the device using the HID-endpoint.
    /// </summary>
    /// <param name="data">The data packet to send.</param>
    /// <param name="channel">The channel to update.</param>
    /// <param name="chunk">The chunk id of the packet. (Required if packets are fragmented.)</param>
    /// <param name="update">A value indicating if the device should update directly after receiving this packet. (If packets are fragmented this should only be true for the last chunk.)</param>
    public void SendHidUpdate(ReadOnlySpan<byte> data, int channel, int chunk, bool update)
    {
        if (data.Length == 0) return;

        Span<byte> sendBuffer = _hidSendBuffer;
        sendBuffer[0] = 0x00;
        sendBuffer[1] = (byte)((channel << 4) | COMMAND_UPDATE);
        sendBuffer[2] = update ? (byte)1 : (byte)0;
        sendBuffer[3] = (byte)chunk;
        data.CopyTo(sendBuffer.Slice(HID_HEADER_LENGTH, data.Length));
        _hidStream.Write(_hidSendBuffer, 0, _hidSendBuffer.Length);
    }

    /// <summary>
    /// Adds a update to the data sent with the next <see cref="FlushBulk"/>.
    /// </summary>
    /// <remarks>
    /// Silently fails if not bulk-updates are supported. (Check <see cref="IsBulkSupported"/>)
    /// </remarks>
    /// <param name="data">The data packet to send.</param>
    /// <param name="channel">The channel to update.</param>
    public void SendBulkUpdate(ReadOnlySpan<byte> data, int channel)
    {
        if ((data.Length == 0) || !IsBulkSupported) return;

        // the same channel twice without a flush in between doesn't fit, so the first one is sent
        if ((BULK_HEADER_LENGTH + _bulkTransferLength + BULK_COMMAND_HEADER_LENGTH + data.Length) > _bulkSendBuffer.Length)
            FlushBulk();

        Span<byte> sendBuffer = _bulkSendBuffer.AsSpan(BULK_HEADER_LENGTH);
        if ((BULK_COMMAND_HEADER_LENGTH + data.Length) > sendBuffer.Length)
            throw new ArgumentException($"The data for channel {channel} is longer than the channels of the device.", nameof(data));

        int payloadSize = data.Length;
        sendBuffer[_bulkTransferLength++] = (byte)((channel << 4) | COMMAND_UPDATE_BULK);
        sendBuffer[_bulkTransferLength++] = (byte)((payloadSize >> 8) & 0xFF);
        sendBuffer[_bulkTransferLength++] = (byte)(payloadSize & 0xFF);
        data.CopyTo(sendBuffer.Slice(_bulkTransferLength, payloadSize));
        _bulkTransferLength += payloadSize;
    }

    /// <summary>
    /// Flushing the bulk endpoint, causing the device to update.
    /// </summary>
    public void FlushBulk()
    {
        if ((_bulkTransferLength == 0) || (_bulkEndpoint == null)) return;

        try
        {
            _bulkSendBuffer[0] = (byte)((_bulkTransferLength >> 8) & 0xFF);
            _bulkSendBuffer[1] = (byte)(_bulkTransferLength & 0xFF);
            _bulkEndpoint.Write(_bulkSendBuffer.AsSpan(0, _bulkTransferLength + BULK_HEADER_LENGTH));
        }
        finally
        {
            // a failed write is dropped, the next update starts fresh
            _bulkTransferLength = 0;
        }
    }

    /// <summary>
    /// Resets all leds to black.
    /// </summary>
    public void Reset()
    {
        Span<byte> black = stackalloc byte[LedMappings.MAX_LEDS_PER_CHANNEL * 3];
        foreach ((int channel, int ledCount, _) in Channels)
            SendHidUpdate(black[..(ledCount * 3)], channel);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The leds keep their colors, use <see cref="Reset"/> to turn them off first.
    /// </remarks>
    public void Dispose()
    {
        _hidStream.Dispose();
        _bulkEndpoint?.Dispose();
    }

    #endregion
}
