using System;
using System.Threading;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing a PlayStation controller.
/// </summary>
/// <remarks>
/// A report always contains all LEDs, so every write sends the latest colors of all of them.
/// When the queue is disposed the controller is turned off if it is open, so it does not keep the last colors.
/// </remarks>
internal abstract class PlayStationUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly byte[] _report;

    private PlayStationConnection _connection;
    private bool _isSetupPending;

    /// <summary>
    /// Gets the connection of the controller.
    /// </summary>
    protected PlayStationTransport Transport { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayStationUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="connection">The connection to the controller. It is owned by the queue.</param>
    /// <param name="transport">The connection of the controller.</param>
    /// <param name="reportLength">The length of a report, the report id included.</param>
    protected PlayStationUpdateQueue(DeviceUpdateLoop loop, PlayStationConnection connection, PlayStationTransport transport, int reportLength)
        : base(loop)
    {
        this._connection = connection;
        this.Transport = transport;

        _report = new byte[reportLength];
    }

    #endregion

    #region Methods

    /// <summary>
    /// Builds the report showing the specified colors.
    /// </summary>
    /// <param name="report">The report to build, all zero.</param>
    /// <param name="keys">The keys of the LEDs to show, LEDs that are not part of them are turned off.</param>
    /// <param name="colors">The colors of the LEDs in the order of <paramref name="keys"/>.</param>
    /// <param name="isFirst">A value indicating whether it is the first report since the controller was opened.</param>
    protected abstract void BuildReport(Span<byte> report, ReadOnlySpan<int> keys, ReadOnlySpan<Color> colors, bool isFirst);

    /// <summary>
    /// Writes the controller through the specified connection from now on.
    /// </summary>
    /// <param name="connection">The new connection to the controller. It is owned by the queue.</param>
    internal void Rebind(PlayStationConnection connection)
    {
        PlayStationConnection old = Interlocked.Exchange(ref _connection, connection);
        if (old != connection)
            old.Dispose();
    }

    /// <summary>
    /// Closes the controller, the next write opens it again.
    /// </summary>
    internal void CloseConnection() => Volatile.Read(ref _connection).Close();

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        if (batch.Changed.IsEmpty && !batch.IsHeartbeat) return UpdateResult.Ok;

        PlayStationConnection connection = Volatile.Read(ref _connection);
        if (connection.Open())
            _isSetupPending = true;

        Write(connection, batch.Keys, batch.Colors);
        _isSetupPending = false;

        return UpdateResult.Ok;
    }

    private void Write(PlayStationConnection connection, ReadOnlySpan<int> keys, ReadOnlySpan<Color> colors)
    {
        _report.AsSpan().Clear();
        BuildReport(_report, keys, colors, _isSetupPending);
        connection.Write(_report);
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        PlayStationConnection connection = Volatile.Read(ref _connection);
        if (connection.IsOpen)
        {
            try { Write(connection, [], []); }
            catch { /* at least we tried */ }
        }

        connection.Dispose();
    }

    #endregion
}
