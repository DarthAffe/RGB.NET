using System;

namespace RGB.NET.Devices.WS281X;

/// <summary>
/// Represents an open serial connection.
/// </summary>
internal interface ISerialConnection : IDisposable
{
    /// <summary>
    /// Gets or sets the time a read waits for data.
    /// </summary>
    TimeSpan ReadTimeout { get; set; }

    /// <summary>
    /// Discards the received data that wasn't read yet.
    /// </summary>
    void DiscardInBuffer();

    /// <summary>
    /// Reads a single byte.
    /// </summary>
    /// <returns>The byte read.</returns>
    /// <exception cref="TimeoutException">No byte was received within <see cref="ReadTimeout"/>.</exception>
    byte ReadByte();

    /// <summary>
    /// Writes the specified data.
    /// </summary>
    /// <param name="buffer">The buffer containing the data.</param>
    /// <param name="offset">The offset of the data in the buffer.</param>
    /// <param name="count">The number of bytes to write.</param>
    void Write(byte[] buffer, int offset, int count);
}
