// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <inheritdoc />
/// <summary>
/// Represents a resolver holding layouts for specific devices.
/// </summary>
/// <remarks>
/// Use it for layouts adjusted by the user.
/// The layouts are stored by <see cref="IRGBDevice.Id"/>, so they follow the device across replugs and restarts.
/// </remarks>
public sealed class DeviceIdLayoutResolver : ILayoutResolver
{
    #region Properties & Fields

    private readonly ConcurrentDictionary<DeviceId, DeviceLayout> _layouts = new();

    #endregion

    #region Methods

    /// <inheritdoc />
    public DeviceLayout? Resolve(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return _layouts.GetValueOrDefault(device.Id);
    }

    /// <summary>
    /// Sets the layout of the device with the specified id.
    /// </summary>
    /// <remarks>
    /// An existing layout is replaced.
    /// </remarks>
    /// <param name="id">The id of the device.</param>
    /// <param name="layout">The layout of the device.</param>
    public void Set(DeviceId id, DeviceLayout layout)
    {
        if (id == default) throw new ArgumentException("The device id is not valid.", nameof(id));
        ArgumentNullException.ThrowIfNull(layout);

        _layouts[id] = layout;
    }

    /// <summary>
    /// Removes the layout of the device with the specified id.
    /// </summary>
    /// <param name="id">The id of the device.</param>
    /// <returns><c>true</c> if a layout was removed; otherwise, <c>false</c>.</returns>
    public bool Remove(DeviceId id) => _layouts.TryRemove(id, out _);

    #endregion
}
