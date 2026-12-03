using System;
using RGB.NET.Devices.WS281X.Protocol;

namespace RGB.NET.Devices.WS281X.Arduino;

/// <inheritdoc />
/// <summary>
/// Represents the transport carrying the frames over a serial port as they are.
/// </summary>
internal sealed class SerialFirmwareTransport : FirmwareTransport
{
    #region Properties & Fields

    private readonly ISerialConnection _connection;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SerialFirmwareTransport"/> class.
    /// </summary>
    /// <param name="connection">The open connection, its timeouts bound the reads and writes. It is owned by the transport.</param>
    internal SerialFirmwareTransport(ISerialConnection connection)
    {
        this._connection = connection;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override void Write(ReadOnlySpan<byte> data) => _connection.Write(data);

    /// <inheritdoc />
    internal override int Read(Span<byte> buffer) => _connection.Read(buffer);

    /// <inheritdoc />
    // Closing a port whose device is gone can throw as well
    public override void Dispose()
    {
        try
        {
            _connection.Dispose();
        }
        catch (Exception) { }
    }

    #endregion
}
