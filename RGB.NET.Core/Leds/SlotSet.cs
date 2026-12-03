using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents one configuration of the LEDs of a device together with the arrays holding one entry per slot.
/// </summary>
/// <remarks>
/// It is replaced as a whole by <see cref="IRGBDevice.ConfigureLeds"/>, so the frame reads it once per device and never sees half a reconfiguration.
/// </remarks>
internal sealed class SlotSet
{
    #region Properties & Fields

    /// <summary>
    /// Gets a slot set without LEDs.
    /// </summary>
    public static SlotSet Empty { get; } = new(LedCollection.Empty);

    /// <summary>
    /// Gets the LEDs in slot order.
    /// </summary>
    public LedCollection Leds { get; }

    /// <summary>
    /// Gets the colors requested for the next update.
    /// </summary>
    public Color[] Requested { get; }

    /// <summary>
    /// Gets the scratch buffer the color corrections are applied to.
    /// </summary>
    public Color[] Corrected { get; }

    /// <summary>
    /// Gets the last colors handed to the update-queue.
    /// </summary>
    /// <remarks>
    /// They have the color corrections applied, are composited over black and rounded to the resolution of the queue.
    /// Only the update-queue writes it, under its lock. It reads the colors to send from it.
    /// New slots start as opaque black. A flush before the first driven color sends black.
    /// </remarks>
    public Color[] Output { get; }

    /// <summary>
    /// Gets the number of slots.
    /// </summary>
    public int Count => Requested.Length;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SlotSet"/> class.
    /// </summary>
    /// <param name="leds">The LEDs in slot order.</param>
    public SlotSet(LedCollection leds)
    {
        this.Leds = leds;
        this.Requested = new Color[leds.Count];
        this.Corrected = new Color[leds.Count];
        this.Output = new Color[leds.Count];

        Array.Fill(Output, new Color(1f, 0, 0, 0));
    }

    #endregion
}
