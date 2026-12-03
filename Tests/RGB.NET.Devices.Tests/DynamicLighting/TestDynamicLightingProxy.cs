using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Devices.Tests.DynamicLighting;

/// <summary>
/// A Dynamic Lighting proxy on a pipe of its own, speaking the protocol as PROTOCOL.md of the proxy describes it.
/// </summary>
/// <remarks>
/// It adds a field and a message type the client does not know to everything it sends, which the client has to skip.
/// </remarks>
internal sealed class TestDynamicLightingProxy : IAsyncDisposable
{
    #region Constants

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptTask;

    private readonly Lock _lock = new();
    private readonly List<Session> _sessions = [];
    private readonly List<Task> _serveTasks = [];
    private readonly Dictionary<int, Device> _devices = [];
    private int _lastHandle;

    /// <summary>
    /// Gets the name of the pipe.
    /// </summary>
    public string PipeName { get; } = $"RGB.NET.Tests.DynamicLighting.{Guid.NewGuid():N}";

    /// <summary>
    /// Gets or sets the protocol version the proxy speaks.
    /// </summary>
    public int Protocol { get; set; } = 1;

    /// <summary>
    /// Gets or sets whether a device is unplugged when it is claimed, like one that drops out right after it was plugged in.
    /// </summary>
    public bool UnplugOnClaim { get; set; }

    /// <summary>
    /// Gets or sets what is awaited before a request is handled, with its type, for a proxy that answers late.
    /// </summary>
    public Func<string, Task> Answering { get; set; }

    /// <summary>
    /// Gets the lines the clients sent, with the name of the client.
    /// </summary>
    public ConcurrentQueue<(string Client, string Line)> Received { get; } = new();

    /// <summary>
    /// Gets the number of sessions that are open.
    /// </summary>
    public int OpenSessionCount
    {
        get
        {
            lock (_lock)
                return _sessions.Count;
        }
    }

    #endregion

    #region Constructors

    public TestDynamicLightingProxy() => _acceptTask = AcceptAsync();

    #endregion

    #region Methods

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                // Owned by the user like the pipe of the proxy, elevated the default owner would be the administrators
                NamedPipeServerStream pipe = NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                                                                             PipeOptions.Asynchronous, 0, 0, CreateSecurity());
                try
                {
                    await pipe.WaitForConnectionAsync(_cts.Token);
                }
                catch
                {
                    await pipe.DisposeAsync();
                    throw;
                }

                lock (_lock)
                    _serveTasks.Add(ServeAsync(new Session(pipe)));
            }
        }
        catch { /* stopped */ }
    }

    private static PipeSecurity CreateSecurity()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        PipeSecurity security = new();
        security.SetOwner(identity.User!);
        security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private async Task ServeAsync(Session session)
    {
        await Task.Yield();

        try
        {
            using StreamReader reader = new(session.Pipe, new UTF8Encoding(false), false, 4096, true);
            string helloLine = await reader.ReadLineAsync(_cts.Token);
            if (helloLine == null) return;

            JsonObject hello = JsonNode.Parse(helloLine)!.AsObject();
            session.Client = (string)hello["client"];
            Received.Enqueue((session.Client, helloLine));

            if (((string)hello["type"] != "hello") || ((int)hello["protocol"] != Protocol))
            {
                await session.SendAsync(new JsonObject { ["type"] = "error", ["code"] = "unsupportedProtocol", ["message"] = "No.", ["supported"] = new JsonArray(Protocol) });
                return;
            }

            JsonArray devices = [];
            lock (_lock)
            {
                foreach (Device device in _devices.Values)
                    devices.Add(Describe(device, session));

                _sessions.Add(session);
            }

            await session.SendAsync(new JsonObject { ["type"] = "welcome", ["protocol"] = Protocol, ["proxy"] = "9.9.9", ["devices"] = devices });
            await session.SendAsync(new JsonObject { ["type"] = "somethingNew" });

            while (await reader.ReadLineAsync(_cts.Token) is { } line)
            {
                Received.Enqueue((session.Client, line));
                await HandleAsync(session, JsonNode.Parse(line)!.AsObject());
            }
        }
        catch { /* closed */ }
        finally
        {
            List<int> released = [];
            lock (_lock)
            {
                _sessions.Remove(session);
                foreach (Device device in _devices.Values.Where(x => x.Owner == session))
                {
                    device.Owner = null;
                    released.Add(device.Handle);
                }
            }

            foreach (int handle in released)
                await BroadcastChangedAsync(handle);

            await session.Pipe.DisposeAsync();
        }
    }

    private async Task HandleAsync(Session session, JsonObject message)
    {
        string type = (string)message["type"];
        int handle = (int)message["device"];

        if (Answering is { } answering)
            await answering(type);

        if ((type == "claim") && UnplugOnClaim)
            await UnplugAsync(handle);

        Device device;
        object owner;
        lock (_lock)
        {
            device = _devices.GetValueOrDefault(handle);
            owner = device?.Owner;
        }

        if (device == null)
        {
            await session.SendAsync(Error("unknownDevice", type, handle));
            return;
        }

        switch (type)
        {
            case "claim" when (owner != null) && (owner != session):
                JsonObject claimed = Error("claimed", type, handle);
                claimed["owner"] = Owner(owner, session);
                await session.SendAsync(claimed);
                break;

            case "claim":
                lock (_lock)
                    device.Owner = session;

                await session.SendAsync(new JsonObject { ["type"] = "claimed", ["device"] = handle });
                if (owner == null)
                    await BroadcastChangedAsync(handle);
                break;

            case "release" or "colors" when owner != session:
                await session.SendAsync(Error("notClaimed", type, handle));
                break;

            case "release":
                lock (_lock)
                    device.Owner = null;

                await session.SendAsync(new JsonObject { ["type"] = "released", ["device"] = handle });
                await BroadcastChangedAsync(handle);
                break;

            case "colors" when ((string)message["colors"]).Length != (device.Lamps.Length * 6):
                await session.SendAsync(Error("invalidColors", type, handle));
                break;
        }
    }

    private static JsonObject Error(string code, string request, int handle)
        => new() { ["type"] = "error", ["code"] = code, ["message"] = $"The proxy says {code}.", ["request"] = request, ["device"] = handle };

    private static JsonNode Owner(object owner, Session session)
        => owner switch
        {
            null => null,
            Session other => new JsonObject { ["client"] = other.Client, ["you"] = other == session },
            _ => new JsonObject { ["client"] = (string)owner, ["you"] = false }
        };

    private static JsonObject Describe(Device device, Session session)
    {
        JsonArray lamps = [];
        foreach (TestLamp lamp in device.Lamps)
            lamps.Add(new JsonObject
                      {
                          ["x"] = lamp.X, ["y"] = lamp.Y, ["z"] = 0, ["purposes"] = new JsonArray("control"),
                          ["levels"] = new JsonObject { ["red"] = 255, ["green"] = 255, ["blue"] = 255, ["intensity"] = 1 },
                          ["fixedColor"] = null, ["latency"] = 2, ["virtualKey"] = lamp.VirtualKey, ["usage"] = lamp.Usage
                      });

        return new JsonObject
               {
                   ["device"] = device.Handle, ["id"] = device.Definition.Id, ["name"] = device.Definition.Name, ["vendorId"] = 4617, ["productId"] = 1, ["version"] = 258,
                   ["kind"] = device.Definition.Kind, ["size"] = new JsonObject { ["width"] = 100, ["height"] = 50, ["depth"] = 5 },
                   ["minUpdateInterval"] = device.Definition.MinUpdateInterval, ["available"] = device.Owner == null ? null : device.IsAvailable,
                   ["owner"] = Owner(device.Owner, session), ["lamps"] = lamps, ["somethingNew"] = 42
               };
    }

    /// <summary>
    /// Plugs in a device, it gets a new handle.
    /// </summary>
    public async Task<int> PlugAsync(TestLampArray definition)
    {
        Device device;
        lock (_lock)
        {
            device = new Device(++_lastHandle, definition);
            _devices.Add(device.Handle, device);
        }

        await BroadcastAsync(session =>
                             {
                                 JsonObject added = Describe(device, session);
                                 added["type"] = "deviceAdded";
                                 return added;
                             });
        return device.Handle;
    }

    /// <summary>
    /// Unplugs a device, its claim ends.
    /// </summary>
    public Task UnplugAsync(int handle)
    {
        lock (_lock)
            _devices.Remove(handle);

        return BroadcastAsync(_ => new JsonObject { ["type"] = "deviceRemoved", ["device"] = handle });
    }

    /// <summary>
    /// Lets another app claim a device, or let go of it with <c>null</c>.
    /// </summary>
    public Task SetExternalOwnerAsync(int handle, string client)
    {
        lock (_lock)
            _devices[handle].Owner = client;

        return BroadcastChangedAsync(handle);
    }

    /// <summary>
    /// Sets whether Windows shows the colors of a device, like an app in the foreground taking it does.
    /// </summary>
    public Task SetAvailableAsync(int handle, bool isAvailable)
    {
        lock (_lock)
            _devices[handle].IsAvailable = isAvailable;

        return BroadcastChangedAsync(handle);
    }

    /// <summary>
    /// Gets the client that owns a device, <c>null</c> if nobody does.
    /// </summary>
    public string GetOwner(int handle)
    {
        lock (_lock)
            return _devices[handle].Owner switch
            {
                Session session => session.Client,
                var owner => (string)owner
            };
    }

    private Task BroadcastChangedAsync(int handle)
        => BroadcastAsync(session =>
                          {
                              Device device;
                              lock (_lock)
                                  device = _devices.GetValueOrDefault(handle);

                              return device == null ? null : new JsonObject
                                                             {
                                                                 ["type"] = "deviceChanged", ["device"] = handle,
                                                                 ["available"] = device.Owner == null ? null : device.IsAvailable,
                                                                 ["owner"] = Owner(device.Owner, session)
                                                             };
                          });

    private async Task BroadcastAsync(Func<Session, JsonObject> create)
    {
        Session[] sessions;
        lock (_lock)
            sessions = [.. _sessions];

        foreach (Session session in sessions)
        {
            try
            {
                if (create(session) is { } message)
                    await session.SendAsync(message);
            }
            catch { /* it is closing */ }
        }
    }

    /// <summary>
    /// Closes all sessions, like a restarted proxy.
    /// </summary>
    public void DropSessions()
    {
        Session[] sessions;
        lock (_lock)
            sessions = [.. _sessions];

        foreach (Session session in sessions)
            session.Pipe.Dispose();
    }

    /// <summary>
    /// Gets the 'colors' lines a client sent for a device.
    /// </summary>
    public IEnumerable<string> GetColors(int handle, int skip = 0)
        => Received.Skip(skip).Select(x => x.Line).Where(x => x.StartsWith("{\"type\":\"colors\",", StringComparison.Ordinal)
                                                         && ((int)JsonNode.Parse(x)!["device"] == handle))
                   .Select(x => (string)JsonNode.Parse(x)!["colors"]);

    /// <summary>
    /// Waits until a client sent a line that matches.
    /// </summary>
    public async Task<string> WaitForAsync(Func<string, bool> predicate)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (DateTime.UtcNow < end)
        {
            string line = Received.Select(x => x.Line).LastOrDefault(predicate);
            if (line != null) return line;

            await Task.Delay(10);
        }

        throw new AssertFailedException("The proxy did not receive the expected line.");
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        await _acceptTask;
        DropSessions();

        Task[] serveTasks;
        lock (_lock)
            serveTasks = [.. _serveTasks];

        await Task.WhenAll(serveTasks);
        _cts.Dispose();
    }

    #endregion

    #region Types

    private sealed class Session(NamedPipeServerStream pipe)
    {
        private readonly SemaphoreSlim _writeLock = new(1, 1);

        public NamedPipeServerStream Pipe { get; } = pipe;

        public string Client { get; set; } = "";

        public async Task SendAsync(JsonObject message)
        {
            byte[] line = Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");

            // The replies and the events do not mix
            await _writeLock.WaitAsync();
            try
            {
                await Pipe.WriteAsync(line);
            }
            finally
            {
                _writeLock.Release();
            }
        }
    }

    private sealed class Device(int handle, TestLampArray definition)
    {
        public int Handle { get; } = handle;

        public TestLampArray Definition { get; } = definition;

        public TestLamp[] Lamps => Definition.Lamps;

        // A session or the name of another app
        public object Owner { get; set; }

        public bool IsAvailable { get; set; } = true;
    }

    #endregion
}

/// <summary>
/// A device of the <see cref="TestDynamicLightingProxy"/>.
/// </summary>
internal sealed record TestLampArray(string Id, string Name, string Kind, TestLamp[] Lamps, double MinUpdateInterval = 10);

/// <summary>
/// A lamp of a <see cref="TestLampArray"/>.
/// </summary>
internal sealed record TestLamp(double X, double Y, int Usage = 0, int VirtualKey = 0);
