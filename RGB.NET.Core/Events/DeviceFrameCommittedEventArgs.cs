using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the information supplied with an <see cref="IRGBDevice.FrameCommitted"/>-event.
/// </summary>
/// <remarks>
/// The same instance is reused for every commit of a device, so it's only valid during the handler.
/// </remarks>
public sealed class DeviceFrameCommittedEventArgs : EventArgs
{
    #region Properties & Fields

    private SlotSet _slots = SlotSet.Empty;

    /// <summary>
    /// Gets the device that was committed.
    /// </summary>
    public IRGBDevice Device { get; }

    /// <summary>
    /// Gets the LEDs of the device in slot order, matching <see cref="Output"/>.
    /// </summary>
    public LedCollection Leds => _slots.Leds;

    /// <summary>
    /// Gets the colors handed to the update queue, one per slot, after the color corrections and rounded to the resolution of the device.
    /// </summary>
    public ReadOnlySpan<Color> Output => _slots.Output;

    /// <summary>
    /// Gets a value indicating whether the commit sent all LEDs.
    /// </summary>
    public bool IsFlush { get; private set; }

    /// <summary>
    /// Gets the number of slots whose output changed in this commit.
    /// </summary>
    public int ChangedCount { get; private set; }

    #endregion

    #region Constructors

    internal DeviceFrameCommittedEventArgs(IRGBDevice device)
    {
        this.Device = device;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Checks if the output of the specified slot changed in this commit.
    /// </summary>
    /// <param name="index">The slot of the LED.</param>
    /// <returns><c>true</c> if the output changed; otherwise, <c>false</c>.</returns>
    public bool IsChanged(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _slots.Count);

        return Bitset.IsSet(_slots.Changed, index);
    }

    internal void Set(SlotSet slots, bool isFlush, int changedCount)
    {
        _slots = slots;
        IsFlush = isFlush;
        ChangedCount = changedCount;
    }

    #endregion
}
