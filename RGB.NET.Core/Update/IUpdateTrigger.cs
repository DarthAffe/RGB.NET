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
    /// Gets a bool indicating if the trigger is started.
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// Occurs when the trigger requests an update.
    /// </summary>
    event UpdateRequestedHandler? UpdateRequested;

    /// <summary>
    /// Starts the trigger. Does nothing if it's already running.
    /// </summary>
    void Start();

    /// <summary>
    /// Stops the trigger. The returned task completes after the last update request has returned.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel waiting for the trigger.</param>
    /// <returns>A task that completes when the trigger is stopped.</returns>
    Task StopAsync(CancellationToken cancellationToken = default);
}
