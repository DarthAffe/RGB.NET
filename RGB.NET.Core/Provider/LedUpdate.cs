using System.Diagnostics;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the new output color of a single LED.
/// </summary>
/// <typeparam name="TKey">The type of the key the device uses to address its LEDs.</typeparam>
[DebuggerDisplay("{Slot} {Key} {Color}")]
public readonly struct LedUpdate<TKey>
    where TKey : notnull
{
    #region Properties & Fields

    /// <summary>
    /// Gets the slot of the LED on its device.
    /// </summary>
    public int Slot { get; }

    /// <summary>
    /// Gets the key the device uses to address the LED.
    /// </summary>
    public TKey Key { get; }

    /// <summary>
    /// Gets the color to write.
    /// </summary>
    /// <remarks>
    /// It is always opaque.
    /// </remarks>
    public Color Color { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LedUpdate{TKey}"/> struct.
    /// </summary>
    /// <param name="slot">The slot of the LED on its device.</param>
    /// <param name="key">The key the device uses to address the LED.</param>
    /// <param name="color">The color to write.</param>
    public LedUpdate(int slot, TKey key, Color color)
    {
        this.Slot = slot;
        this.Key = key;
        this.Color = color;
    }

    #endregion
}
