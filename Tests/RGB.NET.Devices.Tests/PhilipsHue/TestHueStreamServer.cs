using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;
using RGB.NET.Devices.PhilipsHue;

namespace RGB.NET.Devices.Tests.PhilipsHue;

/// <summary>
/// The DTLS side of the fake bridges on 127.0.0.1:2100, the port is fixed like on a real bridge.
/// One server is shared by all fakes of the process, a session goes to the fake whose application id is its PSK identity.
/// The net10 and net11 runs go side by side, so the bind is retried until the other run released the port.
/// </summary>
internal sealed class TestHueStreamServer
{
    #region Constants

    private static readonly TimeSpan BIND_TIMEOUT = TimeSpan.FromSeconds(60);

    // Windows reports an ICMP "port unreachable" of a closed client as error of the next receive
    private const int SIO_UDP_CONNRESET = -1744830452;

    #endregion

    #region Properties & Fields

    private static readonly Lock _lock = new();
    private static TestHueStreamServer _instance;
    private static int _users;

    private static readonly ConcurrentDictionary<string, TestPhilipsHue> _bridges = new(StringComparer.Ordinal);

    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<IPEndPoint, TestHueStreamSession> _sessions = new();
    private readonly Task _receiveTask;

    #endregion

    #region Constructors

    private TestHueStreamServer(UdpClient udp)
    {
        this._udp = udp;

        if (OperatingSystem.IsWindows())
            _udp.Client.IOControl(SIO_UDP_CONNRESET, [0, 0, 0, 0], null);

        _receiveTask = Task.Run(ReceiveLoopAsync);
    }

    #endregion

    #region Methods

    public static void Register(TestPhilipsHue bridge)
    {
        lock (_lock)
        {
            if (_users++ == 0)
                try
                {
                    _instance = new TestHueStreamServer(Bind());
                }
                catch
                {
                    _users--;
                    throw;
                }

            _bridges[bridge.ApplicationKey] = bridge;
        }
    }

    public static void Unregister(TestPhilipsHue bridge)
    {
        TestHueStreamServer stopped = null;
        lock (_lock)
        {
            _bridges.TryRemove(bridge.ApplicationKey, out _);
            if (--_users == 0)
            {
                stopped = _instance;
                _instance = null;
            }
        }

        stopped?.Stop();
    }

    private static UdpClient Bind()
    {
        DateTime end = DateTime.UtcNow + BIND_TIMEOUT;
        while (true)
            try
            {
                return new UdpClient(new IPEndPoint(IPAddress.Loopback, PhilipsHueAPI.STREAM_PORT));
            }
            catch (SocketException ex) when ((ex.SocketErrorCode == SocketError.AddressAlreadyInUse) && (DateTime.UtcNow < end))
            {
                Thread.Sleep(20);
            }
    }

    internal static TestPhilipsHue FindBridge(byte[] identity) => _bridges.Values.FirstOrDefault(x => (x.ApplicationId ?? x.ApplicationKey) == Encoding.UTF8.GetString(identity));

    internal void Send(ReadOnlySpan<byte> datagram, IPEndPoint remote)
    {
        try
        {
            _udp.Send(datagram, remote);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
    }

    internal void Remove(TestHueStreamSession session) => _sessions.TryRemove(session.Remote, out _);

    private async Task ReceiveLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            UdpReceiveResult result;
            try
            {
                result = await _udp.ReceiveAsync(_cts.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            // Every new client endpoint starts a handshake
            _sessions.GetOrAdd(result.RemoteEndPoint, remote => TestHueStreamSession.Start(this, remote, _cts.Token)).Enqueue(result.Buffer);
        }
    }

    private void Stop()
    {
        _cts.Cancel();
        _udp.Dispose();
        _receiveTask.GetAwaiter().GetResult();

        foreach (TestHueStreamSession session in _sessions.Values)
            session.Join();

        _cts.Dispose();
    }

    #endregion
}

/// <summary>
/// A DTLS session of a client with the <see cref="TestHueStreamServer"/>.
/// </summary>
internal sealed class TestHueStreamSession : DatagramTransport
{
    #region Constants

    private const int HANDSHAKE_TIMEOUT = 5000;

    #endregion

    #region Properties & Fields

    private readonly TestHueStreamServer _server;
    private readonly CancellationToken _cancellationToken;
    private readonly BlockingCollection<byte[]> _incoming = [];
    private Thread _thread;

    private volatile bool _isEnded;

    public IPEndPoint Remote { get; }

    /// <summary>
    /// Gets the bridge the client authenticated for, <c>null</c> until the client sent its identity.
    /// </summary>
    public TestPhilipsHue Bridge { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the client ended the session with a close notify.
    /// </summary>
    public bool IsCloseNotified { get; private set; }

    #endregion

    #region Constructors

    private TestHueStreamSession(TestHueStreamServer server, IPEndPoint remote, CancellationToken cancellationToken)
    {
        this._server = server;
        this.Remote = remote;
        this._cancellationToken = cancellationToken;
    }

    #endregion

    #region Methods

    public static TestHueStreamSession Start(TestHueStreamServer server, IPEndPoint remote, CancellationToken cancellationToken)
    {
        TestHueStreamSession session = new(server, remote, cancellationToken);
        session._thread = new Thread(session.Run) { IsBackground = true, Name = "Hue stream session" };
        session._thread.Start();
        return session;
    }

    public void Enqueue(byte[] datagram)
    {
        try
        {
            _incoming.Add(datagram);
        }
        catch (InvalidOperationException) { }
    }

    /// <summary>
    /// Ends the session from the side of the bridge, nothing it receives afterwards is recorded.
    /// </summary>
    public void End() => _isEnded = true;

    public void Join() => _thread.Join();

    private void Run()
    {
        try
        {
            DtlsTransport transport = new DtlsServerProtocol().Accept(new Server(this), this);
            Bridge?.OnSessionOpened(this);

            byte[] buffer = new byte[4096];
            while (!_isEnded && !IsCloseNotified && !_cancellationToken.IsCancellationRequested)
            {
                int length = transport.Receive(buffer, 0, buffer.Length, 100);
                if ((length > 0) && !_isEnded)
                    Bridge?.OnMessage(buffer.AsSpan(0, length).ToArray());
            }
        }
        catch (Exception)
        {
            // A failed handshake or a broken session ends it
        }
        finally
        {
            _incoming.CompleteAdding();
            _server.Remove(this);
            Bridge?.OnSessionClosed(this);
        }
    }

    public int GetReceiveLimit() => 4096;

    public int GetSendLimit() => 1472;

    public int Receive(byte[] buf, int off, int len, int waitMillis) => Receive(buf.AsSpan(off, len), waitMillis);

    public int Receive(Span<byte> buffer, int waitMillis)
    {
        try
        {
            if (!_incoming.TryTake(out byte[] datagram, waitMillis == 0 ? Timeout.Infinite : waitMillis, _cancellationToken)) return -1;

            datagram.CopyTo(buffer);
            return datagram.Length;
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException)
        {
            throw new TlsFatalAlert(AlertDescription.internal_error, ex);
        }
    }

    public void Send(byte[] buf, int off, int len) => Send(buf.AsSpan(off, len));

    public void Send(ReadOnlySpan<byte> buffer) => _server.Send(buffer, Remote);

    public void Close() => _isEnded = true;

    #endregion

    /// <summary>
    /// The DTLS server of the bridge, it knows the client keys of the registered fakes.
    /// </summary>
    private sealed class Server(TestHueStreamSession session) : PskTlsServer(new BcTlsCrypto(), new Identities(session))
    {
        protected override ProtocolVersion[] GetSupportedVersions() => ProtocolVersion.DTLSv12.Only();

        protected override int[] GetSupportedCipherSuites() => [CipherSuite.TLS_PSK_WITH_AES_128_GCM_SHA256];

        public override int GetHandshakeTimeoutMillis() => HANDSHAKE_TIMEOUT;

        public override void NotifyAlertReceived(short alertLevel, short alertDescription)
        {
            if (alertDescription == AlertDescription.close_notify)
                session.IsCloseNotified = true;
        }
    }

    private sealed class Identities(TestHueStreamSession session) : TlsPskIdentityManager
    {
        public byte[] GetHint() => null;

        // Like the bridge, a client is only accepted while the streaming to a configuration is started
        public byte[] GetPsk(byte[] identity)
        {
            TestPhilipsHue bridge = TestHueStreamServer.FindBridge(identity);
            if ((bridge == null) || !bridge.AcceptsStream) return null;

            session.Bridge = bridge;
            return Convert.FromHexString(bridge.ClientKey);
        }
    }
}
