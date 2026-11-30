using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X.Arduino;

/// <summary>
/// Represents the update-queue sending the colors of a channel of an Arduino.
/// </summary>
internal sealed class ArduinoUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly ArduinoController _controller;

    // the set command followed by the colors of all LEDs of the channel, the controller reads exactly that many
    private readonly byte[] _command;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ArduinoUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="controller">The controller of the channel.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="ledCount">The number of LEDs on the channel.</param>
    internal ArduinoUpdateQueue(DeviceUpdateLoop loop, ArduinoController controller, int channel, int ledCount)
        : base(loop)
    {
        this._controller = controller;

        _command = new byte[1 + (ledCount * 3)];
        _command[0] = ArduinoController.GetCommand(channel, ArduinoController.UPDATE_COMMAND);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        // only heartbeats come without changes
        if (batch.Changed.IsEmpty) return _controller.Ping();

        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = 1 + (update.Key * 3);
            _command[offset] = update.Color.R8;
            _command[offset + 1] = update.Color.G8;
            _command[offset + 2] = update.Color.B8;
        }

        return _controller.SendChannel(_command);
    }

    #endregion
}
