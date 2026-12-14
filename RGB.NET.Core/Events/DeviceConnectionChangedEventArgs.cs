using System;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the information supplied with an <see cref="IRGBDevice.ConnectionChanged"/>-event.
/// </summary>
public sealed class DeviceConnectionChangedEventArgs : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// Gets the device whose state changed.
    /// </summary>
    public IRGBDevice Device { get; }

    /// <summary>
    /// Gets the state before the change.
    /// </summary>
    public DeviceConnectionState OldState { get; }

    /// <summary>
    /// Gets the state after the change.
    /// </summary>
    public DeviceConnectionState NewState { get; }

    /// <summary>
    /// Gets the reason of the change.
    /// </summary>
    public ConnectionChangeReason Reason { get; }

    /// <summary>
    /// Gets the exception that caused the change, if there is one.
    /// </summary>
    public Exception? Exception { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceConnectionChangedEventArgs"/> class.
    /// </summary>
    /// <param name="device">The device whose state changed.</param>
    /// <param name="oldState">The state before the change.</param>
    /// <param name="newState">The state after the change.</param>
    /// <param name="reason">The reason of the change.</param>
    /// <param name="exception">The exception that caused the change, if there is one.</param>
    public DeviceConnectionChangedEventArgs(IRGBDevice device, DeviceConnectionState oldState, DeviceConnectionState newState, ConnectionChangeReason reason, Exception? exception = null)
    {
        this.Device = device;
        this.OldState = oldState;
        this.NewState = newState;
        this.Reason = reason;
        this.Exception = exception;
    }

    #endregion
}
