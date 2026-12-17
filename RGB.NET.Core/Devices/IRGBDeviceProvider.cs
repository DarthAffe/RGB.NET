// ReSharper disable EventNeverSubscribedTo.Global

using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core;

/// <summary>
/// Represents a generic device-provider.
/// </summary>
/// <remarks>
/// The interface has internal members, so it is only implemented by providers derived from <see cref="Provider.RGBDeviceProvider{TOptions,TDescriptor}"/>.
/// The surface relies on what the base class guarantees, for example that devices are initialized before they are published.
/// </remarks>
public interface IRGBDeviceProvider : IAsyncDisposable, IDisposable
{
    #region Properties & Fields

    /// <summary>
    /// Gets a bool indicating whether the provider is implemented in Core.
    /// </summary>
    /// <remarks>
    /// Nothing reads it. It only keeps other assemblies from implementing the interface.
    /// </remarks>
    internal bool IsCoreImplementation { get; }

    /// <summary>
    /// Gets the name of this provider.
    /// </summary>
    /// <remarks>
    /// It is also the <see cref="DeviceId.Provider"/> of its devices.
    /// </remarks>
    string Name { get; }

    /// <summary>
    /// Gets the state of the session of this provider.
    /// </summary>
    ProviderState State { get; }

    /// <summary>
    /// Gets the problem the session ran into last, like the failed connect that made it <see cref="ProviderState.Unavailable"/>.
    /// </summary>
    /// <remarks>
    /// It stays while the provider connects again and is <c>null</c> once it is <see cref="ProviderState.Ready"/> or <see cref="ProviderState.Stopped"/>.
    /// Problems of single devices are only reported by <see cref="StartAsync"/>.
    /// </remarks>
    ProviderProblem? Problem { get; }

    /// <summary>
    /// Gets a snapshot of the devices provided by this provider, including the disconnected ones.
    /// </summary>
    ImmutableArray<IRGBDevice> Devices { get; }

    /// <summary>
    /// Gets a bool indicating whether this provider can hand the control over its devices to another application.
    /// </summary>
    /// <remarks>
    /// If it can, the vendor software gets the devices back while the control is released.
    /// If not, <see cref="ReleaseControlAsync"/> still stops writing the devices, but they keep the latest frame.
    /// </remarks>
    bool SupportsControlHandoff { get; }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when devices were added to or removed from this provider.
    /// </summary>
    /// <remarks>
    /// Changes happening together are raised in one event.
    /// It is raised on an internal thread of the provider or on the thread calling one of its methods, and is not posted to the <see cref="SurfaceOptions.EventContext"/>.
    /// </remarks>
    event EventHandler<DevicesChangedEventArgs>? DevicesChanged;

    /// <summary>
    /// Occurs when the <see cref="State"/> changed.
    /// </summary>
    /// <remarks>
    /// It is raised on an internal thread of the provider or on the thread calling one of its methods, and is not posted to the <see cref="SurfaceOptions.EventContext"/>.
    /// </remarks>
    event EventHandler<ProviderStateChangedEventArgs>? StateChanged;

    /// <summary>
    /// Occurs when the <see cref="IRGBDevice.ConnectionState"/> of one of the devices changed.
    /// </summary>
    /// <remarks>
    /// It is raised right after <see cref="IRGBDevice.ConnectionChanged"/> of the device, on the same thread and in the same order, so one handler covers all devices.
    /// It is not posted to the <see cref="SurfaceOptions.EventContext"/>.
    /// </remarks>
    event EventHandler<DeviceConnectionChangedEventArgs>? DeviceConnectionChanged;

    #endregion

    #region Methods

    /// <summary>
    /// Starts this provider and waits for the first enumeration of devices.
    /// </summary>
    /// <remarks>
    /// Problems like a missing SDK or a stopped service do not throw. They are reported in the result and the provider keeps retrying as set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// A provider whose session ended because it is not retried can be started again, what was left of the session is stopped first.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the start.</param>
    /// <returns>The state, the devices and the problems after the start.</returns>
    /// <exception cref="ObjectDisposedException">The provider is disposed.</exception>
    /// <exception cref="InvalidOperationException">The provider is already started and its session is still running.</exception>
    /// <exception cref="OperationCanceledException">The start was cancelled.</exception>
    Task<ProviderStartResult> StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Waits until the colors committed to the connected devices so far were written.
    /// </summary>
    /// <remarks>
    /// <see cref="StopAsync"/> and <see cref="ReleaseControlAsync"/> do not write colors that are still pending, call this before them to send the last frame.
    /// Each device needs one write at most, its rate limit applies. A failed write is not tried again for it.
    /// Devices that are not connected are not waited for, and neither are devices that are disconnected, suspended or removed while waiting.
    /// </remarks>
    /// <param name="cancellationToken">The token to stop waiting. The colors are written anyway.</param>
    /// <returns>A task that completes once the colors were written.</returns>
    /// <exception cref="OperationCanceledException">The caller stopped waiting.</exception>
    Task WaitForPendingWritesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops this provider and removes all its devices.
    /// </summary>
    /// <remarks>
    /// The devices are removed right away, colors that are still pending are not written. To send them, await <see cref="WaitForPendingWritesAsync"/> first.
    /// The SDK is only released once it returned, a hanging SDK keeps the provider <see cref="ProviderState.Stopping"/>.
    /// From a handler of an event of the provider or of its devices await it, do not wait for it, the stop waits for the thread raising the event.
    /// </remarks>
    /// <param name="cancellationToken">The token to stop waiting. The stop itself goes on until it is done.</param>
    /// <returns>A task that completes when the provider is stopped.</returns>
    /// <exception cref="OperationCanceledException">The caller stopped waiting, the provider is still stopping.</exception>
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops writing the devices and hands the control over them to another application if the provider can.
    /// </summary>
    /// <remarks>
    /// Connected devices go to <see cref="DeviceConnectionState.Suspended"/>. Whether the vendor software gets them back is set by <see cref="SupportsControlHandoff"/>,
    /// otherwise they keep the latest frame. Works for every provider, for example before the system goes to sleep.
    /// Does nothing if the control is already released.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the operation.</param>
    /// <returns>A task that completes when the control is released.</returns>
    /// <exception cref="InvalidOperationException">The provider is not started.</exception>
    Task ReleaseControlAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes back the control over the devices after <see cref="ReleaseControlAsync"/>.
    /// </summary>
    /// <remarks>
    /// Suspended devices are connected again. All connected devices are written completely and enumerated again,
    /// so devices that lost their colors or are listed late, like after the system woke up, are covered.
    /// That is also done if the control is not released. Devices that never got a frame are not written, their LEDs are left to the device.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the operation.</param>
    /// <returns>A task that completes when the control is taken back.</returns>
    /// <exception cref="InvalidOperationException">The provider is not started.</exception>
    Task ResumeControlAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Enumerates the devices again.
    /// </summary>
    /// <remarks>
    /// New devices are added and missing ones disconnected, like changes the provider is notified about. It also works for providers that enumerate their devices only once.
    /// It returns right away, the changes are raised by <see cref="DevicesChanged"/> and <see cref="DeviceConnectionChanged"/>.
    /// Does nothing if the session is not connected.
    /// </remarks>
    void RequestRescan();

    /// <summary>
    /// Removes the specified disconnected device right away instead of keeping it for the case the same hardware returns.
    /// </summary>
    /// <param name="device">The device to remove.</param>
    /// <returns><c>true</c> if the device was removed; <c>false</c> if it is not a disconnected device of this provider.</returns>
    bool Remove(IRGBDevice device);

    #endregion
}

/// <inheritdoc />
/// <summary>
/// Represents a generic device-provider created with a known options type.
/// </summary>
/// <remarks>
/// It has no members of its own. It ties a provider to the type of its options, so code creating providers from options can check at compile time that they match.
/// </remarks>
/// <typeparam name="TOptions">The type of the options the provider is created with.</typeparam>
public interface IRGBDeviceProvider<TOptions> : IRGBDeviceProvider
    where TOptions : RGBDeviceProviderOptions;
