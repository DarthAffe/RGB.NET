using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue sending the panels of a Nanoleaf-device as external control stream.
/// </summary>
/// <remarks>
/// Every write sends one frame with all panels. Until the external control is started nothing is sent, all colors are sent once it is.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The queue is disposed by its device, the socket is released in OnDisposed.")]
internal sealed class NanoleafUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly NanoleafTarget _target;
    private readonly Socket _socket;
    private readonly Action _resend;

    private readonly byte[] _frame;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NanoleafUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="target">The external control of the device.</param>
    /// <param name="panels">The panels of the device.</param>
    internal NanoleafUpdateQueue(DeviceUpdateLoop loop, NanoleafTarget target, ImmutableArray<NanoleafPanel> panels)
        : base(loop)
    {
        this._target = target;

        _frame = NanoleafFrame.Create([.. panels.Select(x => x.PanelId)]);
        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

        _resend = RequestResend;
        target.Attach(_resend);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
        {
            Span<byte> data = _frame.AsSpan(NanoleafFrame.GetColorOffset(update.Key), 3);
            data[0] = update.Color.R8;
            data[1] = update.Color.G8;
            data[2] = update.Color.B8;
        }

        // The device ignores the stream until the external control is started, the colors are sent again then
        SocketAddress? address = _target.StreamAddress;
        if (address != null)
            _socket.SendTo(_frame, SocketFlags.None, address);

        return UpdateResult.Ok;
    }

    /// <inheritdoc />
    protected override void OnRebind()
    {
        // The device was gone, so it lost the external control
        _target.RequestStart();
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        _target.Detach(_resend);
        _socket.Dispose();
    }

    #endregion
}
