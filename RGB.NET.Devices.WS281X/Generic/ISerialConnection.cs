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
    /// Discards the received data that was not read yet.
    /// </summary>
    void DiscardInBuffer();

    /// <summary>
    /// Reads the received data, waiting until some arrives.
    /// </summary>
    /// <param name="buffer">The buffer the data is read into.</param>
    /// <returns>The number of bytes read.</returns>
    /// <exception cref="TimeoutException">Nothing was received within <see cref="ReadTimeout"/>.</exception>
    int Read(Span<byte> buffer);

    /// <summary>
    /// Writes the specified data.
    /// </summary>
    /// <param name="data">The data.</param>
    void Write(ReadOnlySpan<byte> data);
}
