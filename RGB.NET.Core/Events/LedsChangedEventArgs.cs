using System;
using System.Collections.Immutable;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the information supplied with an <see cref="IRGBDevice.LedsChanged"/>-event.
/// </summary>
public sealed class LedsChangedEventArgs : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// Gets the device whose LEDs changed.
    /// </summary>
    public IRGBDevice Device { get; }

    /// <summary>
    /// Gets the LEDs that were added.
    /// </summary>
    public ImmutableArray<Led> Added { get; }

    /// <summary>
    /// Gets the LEDs that were removed.
    /// </summary>
    public ImmutableArray<Led> Removed { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LedsChangedEventArgs"/> class.
    /// </summary>
    /// <param name="device">The device whose LEDs changed.</param>
    /// <param name="added">The LEDs that were added. A default array is taken as empty.</param>
    /// <param name="removed">The LEDs that were removed. A default array is taken as empty.</param>
    public LedsChangedEventArgs(IRGBDevice device, ImmutableArray<Led> added, ImmutableArray<Led> removed)
    {
        this.Device = device;
        this.Added = added.IsDefault ? [] : added;
        this.Removed = removed.IsDefault ? [] : removed;
    }

    #endregion
}
