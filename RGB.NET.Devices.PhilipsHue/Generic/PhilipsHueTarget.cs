using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Devices.Network;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the streaming to an entertainment configuration: where the bridge is, its keys and the DTLS session.
/// </summary>
internal sealed class PhilipsHueTarget : StreamTarget
{
    #region Properties & Fields

    private readonly ILogger _logger;
    private readonly string _provider;

    private readonly string _applicationKey;
    private readonly byte[] _clientKey;

    private PhilipsHueStream? _stream;
    private int _startCount;

    // The streaming was started on the bridge and not stopped since
    private bool _isStarted;

    private bool _isOtherStreamerReported;
    private bool _isLossReported;

    /// <summary>
    /// Gets the id of the entertainment configuration.
    /// </summary>
    internal string ConfigurationId { get; }

    /// <summary>
    /// Gets the number of sessions opened so far, a poll that started before a session was opened does not know about it.
    /// </summary>
    internal int StartCount => Volatile.Read(ref _startCount);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PhilipsHueTarget"/> class.
    /// </summary>
    /// <param name="descriptor">The descriptor of the entertainment configuration.</param>
    /// <param name="loopGroup">The group of the update-loop writing the device.</param>
    /// <param name="logger">The logger of the provider.</param>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="onStartRequested">Called when the streaming has to be started again.</param>
    internal PhilipsHueTarget(PhilipsHueDeviceDescriptor descriptor, int loopGroup, ILogger logger, string provider, Action<StreamTarget> onStartRequested)
        : base(descriptor.Address, loopGroup, descriptor.BaseAddress, descriptor.IPAddress, onStartRequested)
    {
        this._logger = logger;
        this._provider = provider;

        _applicationKey = descriptor.ApplicationKey;
        _clientKey = descriptor.ClientKey;
        ConfigurationId = descriptor.EntertainmentConfigurationId;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override async Task<bool> StartAsync(HttpClient client, CancellationToken cancellationToken)
    {
        Uri baseAddress = ApiAddress;

        // A session that is still open is ended, the bridge accepts a new one only after a new start
        CloseStream();
        if (_isStarted)
        {
            await PhilipsHueAPI.SetStreamingAsync(client, baseAddress, _applicationKey, ConfigurationId, false, cancellationToken).ConfigureAwait(false);
            _isStarted = false;
        }

        // Taking over would end the streaming of the other application
        PhilipsHueEntertainmentConfigurationResource configuration = await PhilipsHueAPI.GetEntertainmentConfigurationAsync(client, baseAddress, _applicationKey, ConfigurationId, cancellationToken)
                                                                                        .ConfigureAwait(false);
        if (string.Equals(configuration.Status, PhilipsHueAPI.STATUS_ACTIVE, StringComparison.OrdinalIgnoreCase))
        {
            if (!_isOtherStreamerReported)
                _logger.StreamedByOtherApplication(_provider, Address);

            _isOtherStreamerReported = true;
            return false;
        }

        _isOtherStreamerReported = false;

        await PhilipsHueAPI.SetStreamingAsync(client, baseAddress, _applicationKey, ConfigurationId, true, cancellationToken).ConfigureAwait(false);
        _isStarted = true;

        PhilipsHueStream stream = await PhilipsHueStream.ConnectAsync(new IPEndPoint(IPAddress, PhilipsHueAPI.STREAM_PORT), _applicationKey, _clientKey, cancellationToken).ConfigureAwait(false);
        Interlocked.Exchange(ref _stream, stream)?.Dispose();
        Interlocked.Increment(ref _startCount);
        Resend();

        Volatile.Write(ref _isLossReported, false);
        return true;
    }

    /// <inheritdoc />
    internal override async Task RestoreAsync(HttpClient client)
    {
        if (!_isStarted) return;

        await PhilipsHueAPI.SetStreamingAsync(client, ApiAddress, _applicationKey, ConfigurationId, false, CancellationToken.None).ConfigureAwait(false);
        _isStarted = false;
    }

    /// <inheritdoc />
    internal override bool CloseStream()
    {
        PhilipsHueStream? stream = Interlocked.Exchange(ref _stream, null);
        stream?.Dispose();
        return stream != null;
    }

    /// <summary>
    /// Sends the specified frame through the session. Without a session nothing is sent.
    /// </summary>
    /// <param name="frame">The frame.</param>
    internal void Send(PhilipsHueFrame frame)
    {
        PhilipsHueStream? stream = Volatile.Read(ref _stream);
        if (stream == null) return;

        try
        {
            frame.Send(stream);
        }
        catch (Exception ex)
        {
            // A session closed meanwhile was replaced or stopped on purpose
            if (Interlocked.CompareExchange(ref _stream, null, stream) != stream) return;

            stream.Dispose();
            OnStreamLost(ex);
        }
    }

    /// <summary>
    /// Closes the session if it is still open and requests a new one, called when the bridge ended the streaming.
    /// </summary>
    internal void RestartStream()
    {
        if (CloseStream())
            OnStreamLost(null);
    }

    private void OnStreamLost(Exception? exception)
    {
        if (!Interlocked.Exchange(ref _isLossReported, true))
            _logger.StreamLost(exception, _provider, Address);

        RequestStart();
    }

    /// <inheritdoc />
    internal override void LogStartFailed(Exception exception) => _logger.StreamingFailed(exception, _provider, Address);

    /// <inheritdoc />
    internal override void LogRestoreFailed(Exception exception) => _logger.StopFailed(exception, _provider, Address);

    #endregion
}