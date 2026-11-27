using System;
using System.Threading.Tasks;

namespace RGB.NET.Core;

/// <summary>
/// Offers some extensions and helper-methods for the work with device providers.
/// </summary>
public static class DeviceProviderExtensions
{
    #region Methods

    /// <summary>
    /// Starts the provider and blocks until the first enumeration of devices is done.
    /// </summary>
    /// <param name="provider">The provider to start.</param>
    /// <returns>The state, the devices and the problems after the start.</returns>
    /// <seealso cref="IRGBDeviceProvider.StartAsync"/>
    public static ProviderStartResult Start(this IRGBDeviceProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        // runs on the thread pool, so a captured synchronization context (e.g. a UI thread) can't deadlock the wait
        return Task.Run(() => provider.StartAsync()).GetAwaiter().GetResult();
    }

    #endregion
}
