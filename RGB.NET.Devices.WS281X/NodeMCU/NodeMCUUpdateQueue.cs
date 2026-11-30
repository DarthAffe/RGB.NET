using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X.NodeMCU;

/// <summary>
/// Represents the update-queue sending the colors of a channel of a NodeMCU.
/// </summary>
internal sealed class NodeMCUUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly NodeMCUController _controller;

    // the sequence number, the channel and the colors of all LEDs of the channel, UDP packets can get lost so every write sends all of them
    private readonly byte[] _packet;
    private byte _sequenceNumber;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NodeMCUUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="controller">The controller of the channel.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="ledCount">The number of LEDs on the channel.</param>
    internal NodeMCUUpdateQueue(DeviceUpdateLoop loop, NodeMCUController controller, int channel, int ledCount)
        : base(loop)
    {
        this._controller = controller;

        _packet = new byte[NodeMCUController.HEADER_SIZE + (ledCount * 3)];
        _packet[1] = (byte)channel;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = NodeMCUController.HEADER_SIZE + (update.Key * 3);
            _packet[offset] = update.Color.R8;
            _packet[offset + 1] = update.Color.G8;
            _packet[offset + 2] = update.Color.B8;
        }

        // the controller drops packets that aren't newer than the last one, 0 is never sent so a reset controller takes any
        _sequenceNumber = (byte)Math.Max(1, (_sequenceNumber + 1) % byte.MaxValue);
        _packet[0] = _sequenceNumber;

        return _controller.Send(_packet);
    }

    #endregion
}
