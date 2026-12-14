using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options of a provider added to a <see cref="RGBSurface"/> with <see cref="RGBSurface.AddProviderAsync"/>.
/// </summary>
public sealed class ProviderAttachOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether the present and future devices of the provider are attached to the surface.
    /// </summary>
    /// <remarks>
    /// The default is <c>true</c>.
    /// </remarks>
    public bool AttachDevices { get; set; } = true;

    /// <summary>
    /// Gets or sets a filter deciding which devices are attached.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> all devices are attached.
    /// It runs once per device, for the devices of one provider one at a time.
    /// The provider still loads and controls a filtered device, it is only not drawn on this surface.
    /// Use <see cref="RGBDeviceProviderOptions.DeviceTypes"/> or <see cref="RGBDeviceProviderOptions.DeviceFilter"/> to not load it at all.
    /// </remarks>
    public Func<IRGBDevice, bool>? Filter { get; set; }

    /// <summary>
    /// Gets or sets an action that runs before a device is attached.
    /// </summary>
    /// <remarks>
    /// Use it to apply a saved layout and position. The device is not visible on the surface yet and does not show up at (0, 0) first.
    /// It runs once per device on the thread reporting it, for the devices of one provider one at a time. If one of its actions throws, the exception is logged, the other actions still run and the device is attached anyway.
    /// </remarks>
    public Action<IRGBDevice>? DeviceAdding { get; set; }

    /// <summary>
    /// Gets or sets a bool indicating whether the surface owns the provider.
    /// </summary>
    /// <remarks>
    /// The default is <c>true</c>.
    /// An owned provider is disposed when it is removed or the surface is disposed.
    /// Set it to <c>false</c> if the provider is used after that, added to more than one surface or disposed by someone else, like a DI container.
    /// If <see cref="RGBSurface.AddProviderAsync"/> throws, the provider is not added and not owned, the caller still needs to dispose it.
    /// </remarks>
    public bool OwnsProvider { get; set; } = true;

    #endregion
}
