using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X.Bitwizard;

/// <summary>
/// Represents a Bitwizard WS2812 USB controller. It's sent text commands, one line per LED.
/// </summary>
internal sealed class BitwizardController : SerialController
{
    #region Constants

    private static readonly byte[] EMPTY_LINE = "\n"u8.ToArray();

    #endregion

    #region Properties & Fields

    private readonly BitwizardWS281XDeviceDefinition _definition;

    /// <inheritdoc />
    protected override byte[] PromptRequest => EMPTY_LINE;

    #endregion

    #region Constructors

    internal BitwizardController(BitwizardWS281XDeviceDefinition definition, int index, WS281XControllerContext context)
        : base(definition, index, context, definition.Port, definition.BaudRate)
    {
        this._definition = definition;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ImmutableArray<WS281XChannel> Query(ISerialConnection connection)
        => [.. _definition.Strips.Select(x => new WS281XChannel(x.Pin, x.StripLength))];

    /// <inheritdoc />
    internal override UpdateQueue<int> CreateQueue(DeviceUpdateLoop loop, int channel, int ledCount)
        => new BitwizardUpdateQueue(loop, this, channel * _definition.MaxStripLength);

    #endregion
}
