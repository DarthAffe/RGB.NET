using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X;

/// <summary>
/// Represents a controller connected through a serial port that answers every command with a prompt.
/// </summary>
/// <remarks>
/// A command is only sent after the prompt of the one before was received, so the controller is never sent data while it's busy.
/// </remarks>
internal abstract class SerialController : WS281XController
{
    #region Constants

    private const byte PROMPT = (byte)'>';

    // longer than the latency of USB-serial adapters
    private static readonly TimeSpan DRAIN_TIMEOUT = TimeSpan.FromMilliseconds(50);
    private const int MAX_DRAIN_BYTES = 1024;

    // notices an unplugged controller while the colors don't change
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly string _port;
    private readonly int _baudRate;

    private ISerialConnection? _connection;
    private ImmutableArray<WS281XChannel> _channels = [];

    /// <summary>
    /// Gets the command the controller answers with nothing but a prompt.
    /// </summary>
    protected abstract byte[] PromptRequest { get; }

    #endregion

    #region Constructors

    protected SerialController(WS281XDeviceDefinition definition, int index, WS281XControllerContext context, string port, int baudRate)
        : base(definition, index, context)
    {
        this._port = port;
        this._baudRate = baudRate;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override async ValueTask<WS281XScan> ScanAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
            if (_connection != null) return new WS281XScan(_channels, false);

        // the serial port only reads synchronously, the handshake is bounded by the timeouts
        (ISerialConnection connection, ImmutableArray<WS281XChannel> channels) = await Task.Run(Connect, CancellationToken.None).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            Close(connection);
            cancellationToken.ThrowIfCancellationRequested();
        }

        lock (_lock)
        {
            _connection = connection;
            _channels = channels;
        }

        return new WS281XScan(channels, true);
    }

    private (ISerialConnection Connection, ImmutableArray<WS281XChannel> Channels) Connect()
    {
        ISerialConnection connection = Context.SerialConnector(_port, _baudRate, Context.RequestTimeout);
        try
        {
            // most controllers restart when the port is opened, they answer once they are booted
            connection.DiscardInBuffer();
            connection.ReadTimeout = Context.ConnectTimeout;
            connection.Write(PromptRequest, 0, PromptRequest.Length);
            WaitForPrompt(connection);

            // the prompt printed on boot and the requested one can both arrive
            connection.ReadTimeout = DRAIN_TIMEOUT;
            Drain(connection);

            connection.ReadTimeout = Context.RequestTimeout;
            connection.Write(PromptRequest, 0, PromptRequest.Length);
            return (connection, Query(connection));
        }
        catch
        {
            Close(connection);
            throw;
        }
    }

    /// <summary>
    /// Reads the channels from a controller that was just connected. A prompt is pending before and has to be pending after.
    /// </summary>
    /// <param name="connection">The connection to the controller.</param>
    /// <returns>The channels with at least one LED.</returns>
    protected abstract ImmutableArray<WS281XChannel> Query(ISerialConnection connection);

    /// <summary>
    /// Waits for the prompt of the last command and sends the specified one.
    /// </summary>
    /// <param name="connection">The connection to the controller.</param>
    /// <param name="command">The buffer containing the command.</param>
    /// <param name="count">The length of the command.</param>
    protected static void Command(ISerialConnection connection, byte[] command, int count)
    {
        WaitForPrompt(connection);
        connection.Write(command, 0, count);
    }

    private static void WaitForPrompt(ISerialConnection connection)
    {
        while (connection.ReadByte() != PROMPT) { }
    }

    private static void Drain(ISerialConnection connection)
    {
        try
        {
            for (int i = 0; i < MAX_DRAIN_BYTES; i++)
                connection.ReadByte();
        }
        catch (TimeoutException)
        {
            return;
        }

        throw new InvalidDataException("The controller doesn't stop sending.");
    }

    /// <summary>
    /// Sends the specified command. If it fails the connection is closed and the next scan connects again.
    /// </summary>
    /// <param name="command">The buffer containing the command.</param>
    /// <param name="count">The length of the command.</param>
    /// <returns><see cref="UpdateResult.Ok"/> if the command was sent; otherwise <see cref="UpdateResult.DeviceGone"/>.</returns>
    internal UpdateResult Send(byte[] command, int count)
    {
        lock (_lock)
        {
            if (_connection == null) return UpdateResult.DeviceGone;

            try
            {
                Command(_connection, command, count);
                return UpdateResult.Ok;
            }
            // after a timeout the prompts can't be trusted anymore, a new connection starts over
            catch (Exception ex)
            {
                Context.Logger.ConnectionLost(ex, Context.Provider, Definition.Address);

                Close(_connection);
                _connection = null;
                return UpdateResult.DeviceGone;
            }
        }
    }

    /// <summary>
    /// Checks that the controller still answers.
    /// </summary>
    /// <returns><see cref="UpdateResult.Ok"/> if the controller answered; otherwise <see cref="UpdateResult.DeviceGone"/>.</returns>
    internal UpdateResult Ping() => Send(PromptRequest, PromptRequest.Length);

    /// <inheritdoc />
    internal override void ConfigureLoop(DeviceUpdateLoop loop) => loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

    /// <inheritdoc />
    internal override ValueTask DisconnectAsync()
    {
        ISerialConnection? connection;
        lock (_lock)
        {
            connection = _connection;
            _connection = null;
            _channels = [];
        }

        if (connection != null)
            Close(connection);

        return ValueTask.CompletedTask;
    }

    // closing a port whose device is gone can throw as well
    private static void Close(ISerialConnection connection)
    {
        try
        {
            connection.Dispose();
        }
        catch (Exception) { }
    }

    #endregion
}
