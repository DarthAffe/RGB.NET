// ReSharper disable EventNeverSubscribedTo.Global

using System;
using System.Collections.Generic;

namespace RGB.NET.Core;

/// <summary>
/// Represents a generic device provider.
/// </summary>
public interface IRGBDeviceProvider : IDisposable
{
    #region Properties & Fields

    /// <summary>
    /// Gets a collection of <see cref="IRGBDevice"/> loaded by this <see cref="IRGBDeviceProvider"/>.
    /// </summary>
    IReadOnlyList<IRGBDevice> Devices { get; }

    #endregion

    #region Events

    /// <summary>
    /// Occures when the devices provided by this device provider changed.
    /// </summary>
    event EventHandler<DevicesChangedEventArgs>? DevicesChanged;

    #endregion
}