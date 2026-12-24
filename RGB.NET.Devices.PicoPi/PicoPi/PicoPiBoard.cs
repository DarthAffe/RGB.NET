using System.Linq;
using System.Threading;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents a Pico, independent of the connections to it.
/// </summary>
/// <remarks>
/// Its channels share an update-loop and are shown once per pass.
/// </remarks>
/// <param name="group">The group of the update-loop of the Pico.</param>
internal sealed class PicoPiBoard(int group)
{
    #region Properties & Fields

    private readonly Lock _lock = new();

    // Replaced under the lock when a connection is opened or closed, a pass reads it without the lock
    private volatile PicoPiConnection[] _connections = [];

    /// <summary>
    /// Gets the group of the update-loop of the Pico.
    /// </summary>
    internal int Group { get; } = group;

    #endregion

    #region Methods

    /// <summary>
    /// Called when a connection to the Pico was opened.
    /// </summary>
    /// <param name="connection">The connection.</param>
    internal void OnOpened(PicoPiConnection connection)
    {
        lock (_lock)
            _connections = [.. _connections, connection];
    }

    /// <summary>
    /// Called when a connection to the Pico is closed.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <returns><c>true</c> if it was the last open connection; otherwise, <c>false</c>.</returns>
    internal bool OnClosed(PicoPiConnection connection)
    {
        lock (_lock)
        {
            _connections = [.. _connections.Where(x => x != connection)];
            return _connections.Length == 0;
        }
    }

    /// <summary>
    /// Completes the pass on every open connection.
    /// </summary>
    /// <remarks>
    /// While devices are rebound after a replug some still use the connection from before.
    /// </remarks>
    /// <returns>The result of the pass, the last failure if one failed.</returns>
    internal UpdateResult Flush()
    {
        UpdateResult result = UpdateResult.Ok;
        foreach (PicoPiConnection connection in _connections)
        {
            UpdateResult completed = connection.Complete();
            if (completed != UpdateResult.Ok)
                result = completed;
        }

        return result;
    }

    #endregion
}
