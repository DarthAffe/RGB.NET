using System;
using System.IO;
using System.IO.Ports;

namespace RGB.NET.Devices.WS281X;

/// <inheritdoc />
/// <summary>
/// Represents a serial connection using a <see cref="SerialPort"/>.
/// </summary>
internal sealed class SerialPortConnection : ISerialConnection
{
    #region Properties & Fields

    private readonly SerialPort _serialPort;

    /// <inheritdoc />
    public TimeSpan WriteTimeout
    {
        get => TimeSpan.FromMilliseconds(_serialPort.WriteTimeout);
        set => _serialPort.WriteTimeout = (int)value.TotalMilliseconds;
    }

    #endregion

    #region Constructors

    private SerialPortConnection(SerialPort serialPort)
    {
        this._serialPort = serialPort;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the specified serial port.
    /// </summary>
    /// <param name="port">The name of the port.</param>
    /// <param name="baudRate">The baud rate.</param>
    /// <param name="timeout">The read and write timeout.</param>
    /// <returns>The open connection.</returns>
    internal static ISerialConnection Open(string port, int baudRate, TimeSpan timeout)
    {
        SerialPort serialPort = new(port, baudRate)
                                {
                                    ReadTimeout = (int)timeout.TotalMilliseconds,
                                    WriteTimeout = (int)timeout.TotalMilliseconds,
                                    // Boards with native USB (Leonardo, Pro Micro) only send while DTR is set, Uno and Nano reset on it like on every other open
                                    DtrEnable = true
                                };

        try
        {
            serialPort.Open();
            return new SerialPortConnection(serialPort);
        }
        catch
        {
            serialPort.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public void DiscardInBuffer() => _serialPort.DiscardInBuffer();

    /// <inheritdoc />
    public int Read(Span<byte> buffer)
    {
        int read = _serialPort.BaseStream.Read(buffer);
        return read > 0 ? read : throw new EndOfStreamException("The serial port was closed.");
    }

    /// <inheritdoc />
    public void Write(ReadOnlySpan<byte> data) => _serialPort.BaseStream.Write(data);

    /// <inheritdoc />
    public void Dispose() => _serialPort.Dispose();

    #endregion
}
