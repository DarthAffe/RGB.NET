using System;
using System.Collections.Immutable;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X.Arduino;

/// <summary>
/// Represents an Arduino running the 'RGB.NET_Arduino' sketch.
/// </summary>
/// <remarks>
/// A command is one byte, the channel in the upper and the command in the lower nibble. The colors of a channel follow its set command.
/// </remarks>
internal sealed class ArduinoController : SerialController
{
    #region Constants

    internal const byte COUNT_COMMAND = 0x01;
    internal const byte UPDATE_COMMAND = 0x02;
    internal const byte ASK_PROMPT_COMMAND = 0x0F;

    // the channel is sent in the upper nibble of the command
    internal const int MAX_CHANNELS = 15;

    private static readonly byte[] ASK_PROMPT = [ASK_PROMPT_COMMAND];
    private static readonly byte[] SHOW = [UPDATE_COMMAND];

    #endregion

    #region Properties & Fields

    // only used on the update loop
    private bool _isShowPending;

    /// <inheritdoc />
    protected override byte[] PromptRequest => ASK_PROMPT;

    #endregion

    #region Constructors

    internal ArduinoController(ArduinoWS281XDeviceDefinition definition, int index, WS281XControllerContext context)
        : base(definition, index, context, definition.Port, definition.BaudRate)
    { }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the command for the specified channel. Channel 0 addresses the controller.
    /// </summary>
    internal static byte GetCommand(int channel, byte command) => (byte)((channel << 4) | command);

    /// <inheritdoc />
    protected override ImmutableArray<WS281XChannel> Query(ISerialConnection connection)
    {
        Command(connection, [COUNT_COMMAND], 1);
        int channelCount = Math.Min((int)connection.ReadByte(), MAX_CHANNELS);

        ImmutableArray<WS281XChannel>.Builder channels = ImmutableArray.CreateBuilder<WS281XChannel>(channelCount);
        for (int channel = 1; channel <= channelCount; channel++)
        {
            Command(connection, [GetCommand(channel, COUNT_COMMAND)], 1);
            int ledCount = connection.ReadByte();
            if (ledCount > 0)
                channels.Add(new WS281XChannel(channel, ledCount));
        }

        return channels.DrainToImmutable();
    }

    /// <inheritdoc />
    internal override UpdateQueue<int> CreateQueue(DeviceUpdateLoop loop, int channel, int ledCount) => new ArduinoUpdateQueue(loop, this, channel, ledCount);

    /// <summary>
    /// Sends the colors of a channel. They are shown after the pass.
    /// </summary>
    /// <param name="command">The set command of the channel followed by the colors of all its LEDs.</param>
    /// <returns><see cref="UpdateResult.Ok"/> if the colors were sent; otherwise <see cref="UpdateResult.DeviceGone"/>.</returns>
    internal UpdateResult SendChannel(byte[] command)
    {
        UpdateResult result = Send(command, command.Length);
        if (result == UpdateResult.Ok)
            _isShowPending = true;

        return result;
    }

    /// <inheritdoc />
    internal override UpdateResult OnUpdatePassCompleted()
    {
        if (!_isShowPending) return UpdateResult.Ok;

        // the controller shows all channels at once, so it's done once per pass
        _isShowPending = false;
        return Send(SHOW, SHOW.Length);
    }

    #endregion
}
