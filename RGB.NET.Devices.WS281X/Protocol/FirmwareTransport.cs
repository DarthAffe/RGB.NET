using System;
using System.IO;

#if RGBNET_PICOPI
namespace RGB.NET.Devices.PicoPi.Protocol;
#else
namespace RGB.NET.Devices.WS281X.Protocol;
#endif

/// <summary>
/// Represents the way the requests get to RGB.NET firmware and its answers back.
/// </summary>
internal abstract class FirmwareTransport : IDisposable
{
    #region Methods

    /// <summary>
    /// Writes the specified frames.
    /// </summary>
    /// <param name="data">The frames, only whole ones.</param>
    internal abstract void Write(ReadOnlySpan<byte> data);

    /// <summary>
    /// Reads what the firmware sent, waiting until something arrives.
    /// </summary>
    /// <param name="buffer">The buffer the bytes are read into.</param>
    /// <returns>The number of bytes read.</returns>
    /// <exception cref="TimeoutException">Nothing arrived within the timeout of the connection.</exception>
    /// <exception cref="IOException">The connection is gone.</exception>
    internal abstract int Read(Span<byte> buffer);

    /// <inheritdoc />
    public abstract void Dispose();

    #endregion
}

/// <inheritdoc />
/// <summary>
/// Represents a transport carrying the frames as they are.
/// </summary>
/// <remarks>
/// It is used for serial ports and bulk endpoints.
/// </remarks>
internal sealed class StreamFirmwareTransport : FirmwareTransport
{
    #region Properties & Fields

    private readonly Stream _stream;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamFirmwareTransport"/> class.
    /// </summary>
    /// <param name="stream">The open stream, its timeouts bound the reads and writes. It is owned by the transport.</param>
    internal StreamFirmwareTransport(Stream stream)
    {
        this._stream = stream;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override void Write(ReadOnlySpan<byte> data) => _stream.Write(data);

    /// <inheritdoc />
    internal override int Read(Span<byte> buffer)
    {
        int read = _stream.Read(buffer);
        return read > 0 ? read : throw new EndOfStreamException("The connection to the firmware was closed.");
    }

    /// <inheritdoc />
    public override void Dispose() => _stream.Dispose();

    #endregion
}

/// <inheritdoc />
/// <summary>
/// Represents a transport carrying the stream in HID reports: the number of bytes, then the bytes.
/// </summary>
/// <remarks>
/// v1 firmware answers the version request with a report holding its version 1. It is passed on as the prompt of the v1 sketch,
/// so the client recognizes v1 the same way on every transport.
/// </remarks>
internal sealed class HidFirmwareTransport : FirmwareTransport
{
    #region Properties & Fields

    private readonly Stream _stream;
    private readonly byte[] _outputReport;
    private readonly byte[] _inputReport;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HidFirmwareTransport"/> class.
    /// </summary>
    /// <param name="stream">The open HID stream, its timeouts bound the reads and writes. It is owned by the transport.</param>
    /// <param name="outputReportLength">The length of the output reports, including the report id.</param>
    /// <param name="inputReportLength">The length of the input reports, including the report id.</param>
    internal HidFirmwareTransport(Stream stream, int outputReportLength, int inputReportLength)
    {
        // The report id, the count and the bytes that make the version request a v1 command
        ArgumentOutOfRangeException.ThrowIfLessThan(outputReportLength, 2 + FirmwareProtocol.HID_MIN_REQUEST_CHUNK);
        ArgumentOutOfRangeException.ThrowIfLessThan(inputReportLength, 3);

        this._stream = stream;
        _outputReport = new byte[outputReportLength];
        _inputReport = new byte[inputReportLength];
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override void Write(ReadOnlySpan<byte> data)
    {
        int chunkSize = Math.Min(_outputReport.Length - 2, FirmwareProtocol.HID_CHUNK_SIZE);
        do
        {
            int count = Math.Min(chunkSize, data.Length);

            // The firmware skips the zeros after the last frame
            _outputReport.AsSpan().Clear();
            _outputReport[1] = (byte)Math.Max(count, FirmwareProtocol.HID_MIN_REQUEST_CHUNK);
            data[..count].CopyTo(_outputReport.AsSpan(2));
            _stream.Write(_outputReport);

            data = data[count..];
        } while (!data.IsEmpty);
    }

    /// <inheritdoc />
    internal override int Read(Span<byte> buffer)
    {
        int read = _stream.Read(_inputReport);
        if (read < 2) throw new EndOfStreamException("The connection to the firmware was closed.");

        int count = Math.Min(_inputReport[1], read - 2);

        // Firmware v1 answers the version request with its version and zeros, v2 never sends a single zero
        if ((count == 1) && (_inputReport[2] == 0))
        {
            buffer[0] = FirmwareProtocol.V1_PROMPT;
            return 1;
        }

        count = Math.Min(count, buffer.Length);
        _inputReport.AsSpan(2, count).CopyTo(buffer);
        return count;
    }

    /// <inheritdoc />
    public override void Dispose() => _stream.Dispose();

    #endregion
}
