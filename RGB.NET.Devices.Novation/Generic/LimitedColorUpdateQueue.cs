using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue performing updates for a limited-color novation device.
/// </summary>
internal sealed class LimitedColorUpdateQueue : MidiUpdateQueue
{
    #region Constants

    // Control change 0 with the value 0 turns all LEDs off
    private const uint RESET_MESSAGE = 0xB0;

    // Without blue the closest to a gray or white is both LEDs
    private const float MIN_SATURATION = 0.25f;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LimitedColorUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="ports">The MIDI ports the port of the device is opened from.</param>
    /// <param name="deviceId">The id of the device this queue is performing updates for.</param>
    /// <param name="disposed">Called once the queue is disposed.</param>
    internal LimitedColorUpdateQueue(DeviceUpdateLoop loop, IMidiOutputPorts ports, DeviceId deviceId, Action<MidiUpdateQueue> disposed)
        : base(loop, ports, deviceId, disposed)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void TurnOff(IMidiOutput output, LaunchpadLayout layout) => output.Send(RESET_MESSAGE);

    /// <inheritdoc />
    /// <remarks>
    /// The conversion uses only a limited amount of colors (3 red, 3 yellow, 3 green).
    /// </remarks>
    protected override byte GetVelocity(Color color) => ConvertColor(color);

    /// <summary>
    /// Convert a <see cref="Color"/> to its novation-representation.
    /// </summary>
    /// <param name="color">The <see cref="Color"/> to convert.</param>
    /// <returns>The novation-representation of the <see cref="Color"/>.</returns>
    internal static byte ConvertColor(Color color)
    {
        // The HSV value rounded up to 0..3
        int brightness = ((Math.Max(color.R8, Math.Max(color.G8, color.B8)) * 3) + 254) / 255;

        (float hue, float saturation, _) = color.Hsv;
        if (saturation < MIN_SATURATION) return (byte)(brightness * 17);

        return hue switch
        {
            >= 330 or < 30 => (byte)brightness, // red with brightness 1, 2 or 3
            >= 30 and < 90 => (byte)(brightness * 17), // yellow with brightness 17, 34 or 51
            >= 90 and < 150 => (byte)(brightness * 16), // green with brightness 16, 32 or 48
            _ => 0
        };
    }

    #endregion
}
