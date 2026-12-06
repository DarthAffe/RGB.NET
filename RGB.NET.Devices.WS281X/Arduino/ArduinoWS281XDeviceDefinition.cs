// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.WS281X.Arduino;

// ReSharper disable once InconsistentNaming
/// <inheritdoc />
/// <summary>
/// Represents the configuration of an Arduino running the 'RGB.NET_Arduino' sketch.
/// </summary>
/// <remarks>
/// Every channel with at least one LED is loaded as a device. The channels and their LEDs are read from the controller.
/// The sketch has to be the one that comes with this version, an older one is reported and not used.
/// </remarks>
/// <param name="port">The name of the serial port to connect to, for example "COM3" or "/dev/ttyUSB0".</param>
/// <param name="baudRate">The baud rate set in the sketch. Boards with native USB, like the Leonardo, ignore it.</param>
public sealed class ArduinoWS281XDeviceDefinition(string port, int baudRate = ArduinoWS281XDeviceDefinition.DEFAULT_BAUD_RATE) : WS281XDeviceDefinition
{
    #region Constants

    /// <summary>
    /// The baud rate the sketch uses by default.
    /// </summary>
    public const int DEFAULT_BAUD_RATE = 500000;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the name of the serial port to connect to.
    /// </summary>
    public string Port { get; } = port;

    /// <summary>
    /// Gets the baud rate set in the sketch.
    /// </summary>
    public int BaudRate { get; } = baudRate;

    /// <inheritdoc />
    internal override string Address => Port;

    /// <inheritdoc />
    internal override string ConnectionKey => GetSerialConnectionKey(Port);

    /// <inheritdoc />
    internal override string DefaultManufacturer => "Arduino";

    /// <inheritdoc />
    internal override string DefaultModel => "WS2812 USB";

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override OptionsProblem? GetProblem()
    {
        if (string.IsNullOrWhiteSpace(Port)) return new OptionsProblem(this, nameof(Port), "The port of an Arduino definition cannot be empty.");
        if (BaudRate <= 0) return new OptionsProblem(this, nameof(BaudRate), $"The baud rate of the Arduino at '{Port}' needs to be positive.");
        return null;
    }

    /// <inheritdoc />
    internal override WS281XController CreateController(int index, WS281XControllerContext context) => new ArduinoController(this, index, context);

    #endregion
}
