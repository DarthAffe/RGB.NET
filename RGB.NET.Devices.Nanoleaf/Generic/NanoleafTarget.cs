using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Devices.Network;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents the external control of a Nanoleaf-device: where its API is, where the stream goes and what the device showed before.
/// </summary>
internal sealed class NanoleafTarget : StreamTarget
{
    #region Properties & Fields

    private readonly ILogger _logger;
    private readonly string _provider;

    private volatile Endpoint? _stream;

    // What the device showed before the external control started, null if it is not known
    private volatile NanoleafPreviousState? _previousState;

    /// <summary>
    /// Gets the endpoint the stream is sent to serialized for sending, <c>null</c> while the external control is not started.
    /// </summary>
    internal SocketAddress? StreamAddress => _stream?.Address;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NanoleafTarget"/> class.
    /// </summary>
    /// <param name="descriptor">The descriptor of the device.</param>
    /// <param name="loopGroup">The group of the update-loop writing the device.</param>
    /// <param name="logger">The logger of the provider.</param>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="onStartRequested">Called when the external control has to be started again.</param>
    internal NanoleafTarget(NanoleafDeviceDescriptor descriptor, int loopGroup, ILogger logger, string provider, Action<StreamTarget> onStartRequested)
        : base(descriptor.Address, loopGroup, descriptor.ApiAddress, descriptor.IPAddress, onStartRequested)
    {
        this._logger = logger;
        this._provider = provider;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override async Task<bool> StartAsync(HttpClient client, CancellationToken cancellationToken)
    {
        Uri apiAddress = ApiAddress;
        _previousState ??= NanoleafPreviousState.From(await NanoleafAPI.GetInfoAsync(client, apiAddress, cancellationToken).ConfigureAwait(false));

        await NanoleafAPI.SetPowerAsync(client, apiAddress, true, cancellationToken).ConfigureAwait(false);
        IPEndPoint endPoint = await NanoleafAPI.StartExternalControlAsync(client, apiAddress, cancellationToken).ConfigureAwait(false)
                           ?? new IPEndPoint(IPAddress, NanoleafAPI.STREAM_PORT);

        CountStart();
        if (!endPoint.Equals(_stream?.EndPoint))
            _stream = new Endpoint(endPoint, endPoint.Serialize());

        Resend();
        return true;
    }

    /// <inheritdoc />
    internal override async Task RestoreAsync(HttpClient client)
    {
        NanoleafPreviousState? previousState = _previousState;
        if (previousState == null) return;

        await previousState.RestoreAsync(client, ApiAddress, CancellationToken.None).ConfigureAwait(false);
        _previousState = null;
    }

    /// <summary>
    /// Starts the external control again, called when an effect or color was picked on the device while the provider streams.
    /// </summary>
    /// <param name="state">What the device shows, it is shown again when the external control ends.</param>
    internal void TakeBack(NanoleafPreviousState state)
    {
        // Without a stream the control was released meanwhile
        if (!CloseStream()) return;

        _previousState = state;
        _logger.ExternalControlTakenBack(_provider, Address);
        RequestStart();
    }

    /// <inheritdoc />
    internal override bool CloseStream() => Interlocked.Exchange(ref _stream, null) != null;

    /// <inheritdoc />
    internal override void LogStartFailed(Exception exception) => _logger.ExternalControlFailed(exception, _provider, Address);

    /// <inheritdoc />
    internal override void LogRestoreFailed(Exception exception) => _logger.RestoreFailed(exception, _provider, Address);

    #endregion

    private sealed record Endpoint(IPEndPoint EndPoint, SocketAddress Address);
}