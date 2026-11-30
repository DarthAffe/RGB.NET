// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Devices.WS281X.Arduino;

// ReSharper disable once InconsistentNaming
/// <inheritdoc />
/// <summary>
/// Represents the configuration of an Arduino running the 'RGB.NET_Arduino' sketch.
/// </summary>
/// <remarks>
/// Every channel with at least one LED is loaded as a device. The channels and their LEDs are read from the controller.
/// </remarks>
/// <param name="port">The name of the serial port to connect to, for example "COM3" or "/dev/ttyUSB0".</param>
/// <param name="baudRate">The baud rate set in the sketch.</param>
public sealed class ArduinoWS281XDeviceDefinition(string port, int baudRate = 115200) : WS281XDeviceDefinition
{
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
    internal override void Validate()
    {
        if (string.IsNullOrWhiteSpace(Port)) throw new ArgumentException("Invalid provider options: the port of an Arduino definition can't be empty.");
        if (BaudRate <= 0) throw new ArgumentException($"Invalid provider options: the baud rate of the Arduino at '{Port}' needs to be positive.");
    }

    /// <inheritdoc />
    internal override WS281XController CreateController(int index, WS281XControllerContext context) => new ArduinoController(this, index, context);

    #endregion
}
