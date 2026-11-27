using System;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options every <see cref="IRGBDeviceProvider"/> supports. Providers derive their own options from this class.
/// </summary>
/// <remarks>
/// The provider copies the values when it's created, so changing the options afterwards has no effect.
/// </remarks>
public class RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the types of devices the provider loads.
    /// </summary>
    public RGBDeviceType DeviceTypes { get; set; } = RGBDeviceType.All;

    /// <summary>
    /// Gets or sets a filter deciding which of the found devices are loaded. If <c>null</c> all devices matching <see cref="DeviceTypes"/> are loaded.
    /// </summary>
    public Func<DeviceDescriptor, bool>? DeviceFilter { get; set; }

    /// <summary>
    /// Gets or sets the options for watching devices arrive and depart.
    /// </summary>
    public DeviceWatchOptions Watch { get; set; } = new();

    /// <summary>
    /// Gets or sets the options for connecting the session again after it failed or was lost.
    /// </summary>
    public RetryOptions SessionRetry { get; set; } = new();

    /// <summary>
    /// Gets or sets the time the start waits for the session and the first enumeration of devices.
    /// </summary>
    public TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the minimum time between two writes to a device. If <c>null</c> the default of the provider is used.
    /// </summary>
    public TimeSpan? MinUpdateInterval { get; set; }

    /// <summary>
    /// Gets or sets the time provider used for watching, retries and the update loops.
    /// </summary>
    public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    #endregion
}
