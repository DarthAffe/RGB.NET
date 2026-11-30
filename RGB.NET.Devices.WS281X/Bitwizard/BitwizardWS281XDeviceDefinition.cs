// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Devices.WS281X.Bitwizard;

// ReSharper disable once InconsistentNaming
/// <inheritdoc />
/// <summary>
/// Represents the configuration of a Bitwizard WS2812 USB controller, or an Arduino running the 'RGB.NET_Bitwizard_compatible' sketch.
/// </summary>
/// <remarks>
/// The controller can't report its stripes, every stripe is configured in <see cref="Strips"/> and loaded as a device.
/// </remarks>
public sealed class BitwizardWS281XDeviceDefinition : WS281XDeviceDefinition
{
    #region Constants

    private const int MAX_LEDS = (LedId.LedStripe2048 - LedId.LedStripe1) + 1;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the name of the serial port to connect to.
    /// </summary>
    public string Port { get; }

    /// <summary>
    /// Gets the baud rate of the controller.
    /// </summary>
    public int BaudRate { get; }

    /// <summary>
    /// Gets the LED-stripes attached to the controller.
    /// </summary>
    public IReadOnlyList<(int Pin, int StripLength)> Strips { get; }

    /// <summary>
    /// Gets the number of LEDs controlled by one pin.
    /// This only needs to be changed if the firmware of the controller is changed.
    /// </summary>
    public int MaxStripLength { get; init; } = 384;

    /// <inheritdoc />
    internal override string Address => Port;

    /// <inheritdoc />
    internal override string ConnectionKey => GetSerialConnectionKey(Port);

    /// <inheritdoc />
    internal override string DefaultManufacturer => "Bitwizard";

    /// <inheritdoc />
    internal override string DefaultModel => "WS2812 USB";

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BitwizardWS281XDeviceDefinition"/> class.
    /// </summary>
    /// <param name="port">The name of the serial port to connect to, for example "COM3" or "/dev/ttyUSB0".</param>
    /// <param name="baudRate">The baud rate of the controller.</param>
    /// <param name="strips">The LED-stripes attached to the controller.</param>
    public BitwizardWS281XDeviceDefinition(string port, int baudRate = 115200, params (int pin, int stripLength)[] strips)
    {
        this.Port = port;
        this.BaudRate = baudRate;
        this.Strips = strips == null ? [] : ImmutableArray.Create(strips);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override void Validate()
    {
        if (string.IsNullOrWhiteSpace(Port)) throw new ArgumentException("Invalid provider options: the port of a Bitwizard definition can't be empty.");
        if (BaudRate <= 0) throw new ArgumentException($"Invalid provider options: the baud rate of the Bitwizard controller at '{Port}' needs to be positive.");
        if (MaxStripLength <= 0) throw new ArgumentException($"Invalid provider options: the {nameof(MaxStripLength)} of the Bitwizard controller at '{Port}' needs to be positive.");

        HashSet<int> pins = [];
        foreach ((int pin, int stripLength) in Strips)
        {
            if (pin < 0) throw new ArgumentException($"Invalid provider options: the pin {pin} of the Bitwizard controller at '{Port}' can't be negative.");
            if (!pins.Add(pin)) throw new ArgumentException($"Invalid provider options: the pin {pin} of the Bitwizard controller at '{Port}' is configured more than once.");
            if ((stripLength <= 0) || (stripLength > MaxStripLength) || (stripLength > MAX_LEDS))
                throw new ArgumentException($"Invalid provider options: the stripe on pin {pin} of the Bitwizard controller at '{Port}' needs between 1 and {Math.Min(MaxStripLength, MAX_LEDS)} LEDs.");
        }
    }

    /// <inheritdoc />
    internal override WS281XController CreateController(int index, WS281XControllerContext context) => new BitwizardController(this, index, context);

    #endregion
}
