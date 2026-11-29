using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents the update-queue writing one channel of a Pico.
/// </summary>
/// <remarks>
/// The firmware takes the whole channel at once, so the changed leds are written into one buffer per queue and the buffer is sent.
/// </remarks>
internal sealed class PicoPiUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly int _channel;
    private readonly byte[] _buffer;
    private volatile PicoPiConnection _connection;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="connection">The connection to the Pico. It's acquired by the queue.</param>
    /// <param name="channel">The channel to update.</param>
    /// <param name="ledCount">The number of leds of the channel.</param>
    internal PicoPiUpdateQueue(DeviceUpdateLoop loop, PicoPiConnection connection, int channel, int ledCount)
        : base(loop)
    {
        this._channel = channel;

        _buffer = new byte[ledCount * 3];

        connection.Acquire();
        _connection = connection;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Writes the channel through the specified connection from now on.
    /// </summary>
    /// <param name="connection">The new connection to the Pico.</param>
    internal void Rebind(PicoPiConnection connection)
    {
        PicoPiConnection old = _connection;
        if (connection == old) return;

        connection.Acquire();
        _connection = connection;
        old.Release();
    }

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        if (batch.Changed.IsEmpty) return UpdateResult.Ok;

        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = update.Key * 3;
            _buffer[offset] = update.Color.R8;
            _buffer[offset + 1] = update.Color.G8;
            _buffer[offset + 2] = update.Color.B8;
        }

        return _connection.Send(_buffer, _channel);
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _connection.Release();

    #endregion
}
