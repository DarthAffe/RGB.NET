using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.PicoPi.Protocol;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing one channel of a Pico.
/// </summary>
/// <remarks>
/// The changed leds are written into a SET of the whole channel, which is posted. The pass shows all channels of the Pico at once.
/// </remarks>
internal sealed class PicoPiUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly byte[] _frame;
    private volatile PicoPiConnection _connection;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PicoPiUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="connection">The connection to the Pico. It is acquired by the queue.</param>
    /// <param name="channel">The channel to update, numbered from 1.</param>
    /// <param name="ledCount">The number of leds of the channel.</param>
    internal PicoPiUpdateQueue(DeviceUpdateLoop loop, PicoPiConnection connection, int channel, int ledCount)
        : base(loop)
    {
        // The firmware numbers the channels from 0
        _frame = FirmwareProtocol.CreateSet(channel - 1, 0, ledCount);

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

        Span<byte> colors = FirmwareProtocol.GetColors(_frame);
        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = update.Key * 3;
            colors[offset] = update.Color.R8;
            colors[offset + 1] = update.Color.G8;
            colors[offset + 2] = update.Color.B8;
        }

        FirmwareProtocol.Seal(_frame);
        return _connection.Send(_frame);
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _connection.Release();

    #endregion
}
