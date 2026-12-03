using System;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core;

/// <summary>
/// Represents a trigger causing updates.
/// </summary>
public interface IUpdateTrigger : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Gets a bool indicating whether the trigger is started.
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// Occurs when the trigger requests an update.
    /// </summary>
    event UpdateRequestedHandler? UpdateRequested;

    /// <summary>
    /// Starts the trigger.
    /// </summary>
    /// <remarks>
    /// Does nothing if it is already running.
    /// </remarks>
    void Start();

    /// <summary>
    /// Stops the trigger and blocks until the last update request has returned.
    /// </summary>
#pragma warning disable CA1716 // Counterpart of Start
    void Stop();
#pragma warning restore CA1716

    /// <summary>
    /// Stops the trigger.
    /// </summary>
    /// <remarks>
    /// The returned task completes after the last update request has returned.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel waiting for the trigger.</param>
    /// <returns>A task that completes when the trigger is stopped.</returns>
    Task StopAsync(CancellationToken cancellationToken = default);
}
