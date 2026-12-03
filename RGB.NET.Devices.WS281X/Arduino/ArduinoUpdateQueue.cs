using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.WS281X.Protocol;

namespace RGB.NET.Devices.WS281X.Arduino;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue sending the colors of a channel of an Arduino.
/// </summary>
internal sealed class ArduinoUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly ArduinoController _controller;

    // the SET of all LEDs of the channel, the colors are changed in place
    private readonly byte[] _frame;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ArduinoUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="controller">The controller of the channel.</param>
    /// <param name="channel">The channel, numbered from 1.</param>
    /// <param name="ledCount">The number of LEDs on the channel.</param>
    internal ArduinoUpdateQueue(DeviceUpdateLoop loop, ArduinoController controller, int channel, int ledCount)
        : base(loop)
    {
        this._controller = controller;

        _frame = FirmwareProtocol.CreateSet(channel - 1, 0, ledCount);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        // only heartbeats come without changes
        if (batch.Changed.IsEmpty) return _controller.Ping();

        Span<byte> colors = FirmwareProtocol.GetColors(_frame);
        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = update.Key * 3;
            colors[offset] = update.Color.R8;
            colors[offset + 1] = update.Color.G8;
            colors[offset + 2] = update.Color.B8;
        }

        FirmwareProtocol.Seal(_frame);
        return _controller.SendColors(_frame);
    }

    #endregion
}
