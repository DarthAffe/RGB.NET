namespace RGB.NET.Devices.Novation;

/// <summary>
/// Represents the MIDI message a LED of a Novation device is set with.
/// </summary>
/// <remarks>
/// The velocity of the message is the color.
/// </remarks>
/// <param name="Status">The status byte of the message, 0x90 (note on) or 0xB0 (control change) on channel 1.</param>
/// <param name="Number">The note or controller number of the LED.</param>
public readonly record struct NovationLedKey(byte Status, byte Number)
{
    #region Constants

    private const byte CONTROL_CHANGE = 0xB0;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets an index from 0 to 255 that is unique for every key.
    /// </summary>
    internal int Index => (Status == CONTROL_CHANGE ? 128 : 0) | (Number & 0x7F);

    #endregion

    #region Methods

    /// <summary>
    /// Creates the short message setting the LED to the specified velocity.
    /// </summary>
    /// <param name="velocity">The velocity.</param>
    /// <returns>The message packed like winmm expects it.</returns>
    internal uint CreateMessage(byte velocity) => (uint)(Status | (Number << 8) | ((velocity & 0x7F) << 16));

    #endregion
}
