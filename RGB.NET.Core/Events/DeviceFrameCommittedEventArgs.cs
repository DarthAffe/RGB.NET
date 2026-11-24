using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the information supplied with an <see cref="IRGBDevice.FrameCommitted"/>-event.
/// </summary>
/// <remarks>
/// It points to the buffers of the device, which are overwritten by the next commit, so it can only be used during the handler.
/// Copy the colors to keep them.
/// </remarks>
public readonly ref struct DeviceFrameCommittedEventArgs
{
    #region Properties & Fields

    private readonly ReadOnlySpan<ulong> _changed;

    /// <summary>
    /// Gets the device that was committed.
    /// </summary>
    public IRGBDevice Device { get; }

    /// <summary>
    /// Gets the LEDs of the device in slot order, matching <see cref="Output"/>.
    /// </summary>
    public LedCollection Leds { get; }

    /// <summary>
    /// Gets the colors handed to the update queue, one per slot, after the color corrections and rounded to the resolution of the device.
    /// </summary>
    public ReadOnlySpan<Color> Output { get; }

    /// <summary>
    /// Gets a value indicating whether the commit sent all LEDs.
    /// </summary>
    public bool IsFlush { get; }

    /// <summary>
    /// Gets the number of slots whose output changed in this commit.
    /// </summary>
    public int ChangedCount { get; }

    #endregion

    #region Constructors

    internal DeviceFrameCommittedEventArgs(IRGBDevice device, SlotSet slots, bool isFlush, int changedCount)
    {
        this.Device = device;
        this.Leds = slots.Leds;
        this.Output = slots.Output;
        this.IsFlush = isFlush;
        this.ChangedCount = changedCount;
        this._changed = slots.Changed;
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
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Output.Length);

        return Bitset.IsSet(_changed, index);
    }

    #endregion
}

/// <summary>
/// Represents the handler of the <see cref="IRGBDevice.FrameCommitted"/>-event.
/// </summary>
/// <param name="sender">The device that was committed.</param>
/// <param name="args">The committed frame, only valid during the handler.</param>
public delegate void DeviceFrameCommittedHandler(IRGBDevice sender, DeviceFrameCommittedEventArgs args);
