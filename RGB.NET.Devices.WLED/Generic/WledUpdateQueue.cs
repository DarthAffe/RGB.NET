using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WLED;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue sending the LEDs of a WLED-device as DDP packets.
/// </summary>
/// <remarks>
/// The frame is split into packets of up to 480 LEDs, see <see cref="DdpFrame"/>. The last one has the push flag, so WLED shows the frame once it is complete.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The queue is disposed by its device, the socket is released in OnDisposed.")]
internal sealed class WledUpdateQueue : UpdateQueue<int>
{
    #region Constants

    /// <summary>
    /// The UDP port WLED receives DDP on.
    /// </summary>
    internal const int DDP_PORT = DdpFrame.DEFAULT_PORT;

    #endregion

    #region Properties & Fields

    private readonly WledTarget _target;
    private readonly Socket _socket;
    private readonly DdpFrame _frame;
    private byte _sequence;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WledUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="target">The endpoint of the device.</param>
    /// <param name="ledCount">The number of LEDs of the device.</param>
    internal WledUpdateQueue(DeviceUpdateLoop loop, WledTarget target, int ledCount)
        : base(loop)
    {
        this._target = target;

        _frame = new DdpFrame(ledCount);
        _socket = new Socket(target.EndPoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
            _frame.SetColor(update.Key, update.Color);

        // UDP packets can get lost, so every write sends all LEDs
        _frame.Send(_socket, _target.Address, ref _sequence);

        return UpdateResult.Ok;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _socket.Dispose();

    #endregion
}
