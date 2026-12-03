using System;
using System.Collections.Immutable;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the information supplied with a <see cref="IRGBDeviceProvider.DevicesChanged"/>- or <see cref="RGBSurface.DevicesChanged"/>-event.
/// </summary>
public sealed class DevicesChangedEventArgs : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// Gets the devices that were added.
    /// </summary>
    public ImmutableArray<IRGBDevice> Added { get; }

    /// <summary>
    /// Gets the devices that were removed.
    /// </summary>
    public ImmutableArray<IRGBDevice> Removed { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DevicesChangedEventArgs"/> class.
    /// </summary>
    /// <param name="added">The devices that were added.</param>
    /// <param name="removed">The devices that were removed.</param>
    public DevicesChangedEventArgs(ImmutableArray<IRGBDevice> added, ImmutableArray<IRGBDevice> removed)
    {
        this.Added = added.IsDefault ? [] : added;
        this.Removed = removed.IsDefault ? [] : removed;
    }

    #endregion
}
