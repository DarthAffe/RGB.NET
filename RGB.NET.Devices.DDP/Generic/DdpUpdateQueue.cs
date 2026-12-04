using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DDP;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue sending the LEDs of a device as DDP packets.
/// </summary>
/// <remarks>
/// The frame is split into packets of up to 480 LEDs, see <see cref="DdpFrame"/>. The last one has the push flag, so the receiver shows the frame once it is complete.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The queue is disposed by its device, the socket is released in OnDisposed.")]
internal sealed class DdpUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly DdpReceiver _receiver;
    private readonly DdpFrame _frame;
    private Socket? _socket;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DdpUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="receiver">The receiver of the device.</param>
    /// <param name="ledCount">The number of LEDs of the device.</param>
    /// <param name="offset">The index of the first LED of the device on the receiver.</param>
    internal DdpUpdateQueue(DeviceUpdateLoop loop, DdpReceiver receiver, int ledCount, int offset)
        : base(loop)
    {
        this._receiver = receiver;

        _frame = new DdpFrame(ledCount, offset);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
            _frame.SetColor(update.Key, update.Color);

        // The device is only present once the host name is resolved
        DdpReceiver.Endpoint? endpoint = _receiver.Current;
        if (endpoint == null) return UpdateResult.Retry;

        // A host name can resolve to IPv6 after it resolved to IPv4
        if (_socket?.AddressFamily != endpoint.EndPoint.AddressFamily)
        {
            _socket?.Dispose();
            _socket = new Socket(endpoint.EndPoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        }

        // UDP packets can get lost, so every write sends all LEDs
        _frame.Send(_socket, endpoint.Address);

        return UpdateResult.Ok;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _socket?.Dispose();

    #endregion
}
