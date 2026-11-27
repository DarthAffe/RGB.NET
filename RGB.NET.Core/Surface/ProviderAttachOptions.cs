using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options of a provider added to a <see cref="RGBSurface"/> with <see cref="RGBSurface.AddProviderAsync"/>.
/// </summary>
public sealed class ProviderAttachOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating if the present and future devices of the provider are attached to the surface. The default is <c>true</c>.
    /// </summary>
    public bool AttachDevices { get; set; } = true;

    /// <summary>
    /// Gets or sets a filter deciding which devices are attached. If <c>null</c> all devices are attached.
    /// </summary>
    public Func<IRGBDevice, bool>? Filter { get; set; }

    /// <summary>
    /// Gets or sets an action that runs before a device is attached, for example to apply a saved layout and position.
    /// The device isn't visible on the surface yet, so it doesn't show up at (0, 0) first.
    /// </summary>
    /// <remarks>
    /// It runs on the thread reporting the device. If it throws, the exception is logged and the device is attached anyway.
    /// </remarks>
    public Action<IRGBDevice>? DeviceAdding { get; set; }

    /// <summary>
    /// Gets or sets a bool indicating if the surface owns the provider and disposes it when the provider is removed or the surface is disposed.
    /// </summary>
    public bool OwnsProvider { get; set; }

    #endregion
}
