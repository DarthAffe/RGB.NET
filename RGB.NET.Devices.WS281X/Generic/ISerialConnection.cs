using System;

namespace RGB.NET.Devices.WS281X;

/// <summary>
/// Represents an open serial connection.
/// </summary>
internal interface ISerialConnection : IDisposable
{
    /// <summary>
    /// Gets or sets the time a write may take.
    /// </summary>
    TimeSpan WriteTimeout { get; set; }

    /// <summary>
    /// Discards the received data that was not read yet.
    /// </summary>
    void DiscardInBuffer();

    /// <summary>
    /// Reads the received data, waiting until some arrives.
    /// </summary>
    /// <param name="buffer">The buffer the data is read into.</param>
    /// <returns>The number of bytes read.</returns>
    /// <exception cref="TimeoutException">Nothing was received within the timeout the connection was opened with.</exception>
    int Read(Span<byte> buffer);

    /// <summary>
    /// Writes the specified data.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <exception cref="TimeoutException">The data was not written within <see cref="WriteTimeout"/>.</exception>
    void Write(ReadOnlySpan<byte> data);
}
