using System.Threading;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents a Pico, independent of the connections to it. Its channels share an update loop, so the bulk-updates of all of them are flushed once per pass.
/// </summary>
/// <param name="group">The group of the update loop of the Pico.</param>
internal sealed class PicoPiBoard(int group)
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private int _openConnections;
    private volatile PicoPiConnection? _bulkConnection;

    /// <summary>
    /// Gets the group of the update loop of the Pico.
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
        {
            _openConnections++;
            if (connection.UsesBulk)
                _bulkConnection = connection;
        }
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
            if (_bulkConnection == connection)
                _bulkConnection = null;

            return --_openConnections == 0;
        }
    }

    /// <summary>
    /// Sends the bulk-updates of the last opened connection using bulk.
    /// </summary>
    /// <returns>The result of the write.</returns>
    internal UpdateResult Flush() => _bulkConnection?.Flush() ?? UpdateResult.Ok;

    #endregion
}
