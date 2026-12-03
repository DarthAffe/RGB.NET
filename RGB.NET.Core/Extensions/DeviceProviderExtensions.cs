using System;
using System.Threading.Tasks;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Offers some extensions and helper-methods for the work with device-providers.
/// </summary>
/// <remarks>
/// The blocking methods throw if they are called from a handler of an event of a provider or of the connection of a device, the async ones have to be awaited there.
/// </remarks>
public static class DeviceProviderExtensions
{
    #region Methods

    /// <summary>
    /// Starts the provider and blocks until the first enumeration of devices is done.
    /// </summary>
    /// <param name="provider">The provider to start.</param>
    /// <returns>The state, the devices and the problems after the start.</returns>
    /// <exception cref="InvalidOperationException">The provider is already started, or it is called from a handler of an event of a provider or of the connection of a device.</exception>
    /// <seealso cref="IRGBDeviceProvider.StartAsync"/>
    public static ProviderStartResult Start(this IRGBDeviceProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ProviderEventScope.ThrowIfActive($"The provider '{provider.Name}' cannot be started", nameof(IRGBDeviceProvider.StartAsync));

        return Wait(() => provider.StartAsync());
    }

    /// <summary>
    /// Stops the provider and blocks until it is stopped and all its devices are removed.
    /// </summary>
    /// <param name="provider">The provider to stop.</param>
    /// <exception cref="InvalidOperationException">It is called from a handler of an event of a provider or of the connection of a device.</exception>
    /// <seealso cref="IRGBDeviceProvider.StopAsync"/>
    public static void Stop(this IRGBDeviceProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ProviderEventScope.ThrowIfActive($"The provider '{provider.Name}' cannot be stopped", nameof(IRGBDeviceProvider.StopAsync));

        Wait(() => provider.StopAsync());
    }

    /// <summary>
    /// Hands the control over the devices of the provider to another application and blocks until it is done.
    /// </summary>
    /// <param name="provider">The provider releasing the control.</param>
    /// <exception cref="NotSupportedException"><see cref="IRGBDeviceProvider.SupportsControlHandoff"/> is <c>false</c>.</exception>
    /// <exception cref="InvalidOperationException">The provider is not started, or it is called from a handler of an event of a provider or of the connection of a device.</exception>
    /// <seealso cref="IRGBDeviceProvider.ReleaseControlAsync"/>
    public static void ReleaseControl(this IRGBDeviceProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ProviderEventScope.ThrowIfActive($"The provider '{provider.Name}' cannot release the control", nameof(IRGBDeviceProvider.ReleaseControlAsync));

        Wait(() => provider.ReleaseControlAsync());
    }

    /// <summary>
    /// Takes back the control over the devices of the provider and blocks until it is done.
    /// </summary>
    /// <param name="provider">The provider resuming the control.</param>
    /// <exception cref="NotSupportedException"><see cref="IRGBDeviceProvider.SupportsControlHandoff"/> is <c>false</c>.</exception>
    /// <exception cref="InvalidOperationException">The provider is not started, or it is called from a handler of an event of a provider or of the connection of a device.</exception>
    /// <seealso cref="IRGBDeviceProvider.ResumeControlAsync"/>
    public static void ResumeControl(this IRGBDeviceProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ProviderEventScope.ThrowIfActive($"The provider '{provider.Name}' cannot resume the control", nameof(IRGBDeviceProvider.ResumeControlAsync));

        Wait(() => provider.ResumeControlAsync());
    }

    // Runs on the thread pool, so a captured synchronization context (e.g. a UI thread) cannot deadlock the wait
    private static void Wait(Func<Task> operation) => Task.Run(operation).GetAwaiter().GetResult();

    private static T Wait<T>(Func<Task<T>> operation) => Task.Run(operation).GetAwaiter().GetResult();

    #endregion
}
