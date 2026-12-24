using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using WootingRgbSdk;

namespace RGB.NET.Devices.Tests.Wooting;

/// <summary>
/// Represents a fake Wooting RGB gRPC-service on a loopback port.
/// </summary>
/// <remarks>
/// It speaks gRPC over HTTP/2 itself: a unary call is one message with a 5 byte prefix each way, the status is sent in the trailers.
/// Generated server code would bring its own copies of the message types the provider already has.
/// </remarks>
internal sealed class TestWootingService : IAsyncDisposable
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly List<RgbGetConnectedDevicesResponse.Types.RgbDevice> _devices = [];
    private LocalHttpServer _server;
    private readonly int _port;

    /// <summary>
    /// Gets the address of the service.
    /// </summary>
    public Uri Address { get; }

    /// <summary>
    /// Gets the calls in the order they were made.
    /// </summary>
    public ConcurrentQueue<Call> Calls { get; } = new();

    /// <summary>
    /// Sets a value indicating whether the service fails to give the control over its devices.
    /// </summary>
    public volatile bool RefusesControl;

    /// <summary>
    /// Sets the id of a device the service lost, but still reports. It fails to give the control over it.
    /// </summary>
    public ulong LostDevice
    {
        private get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    #endregion

    #region Constructors

    public TestWootingService()
    {
        _server = LocalHttpServer.Start(HandleAsync, protocols: HttpProtocols.Http2);
        _port = _server.Port;
        Address = new Uri($"http://{_server.Authority}");
    }

    #endregion

    #region Methods

    /// <summary>
    /// Stops the service, its port refuses connections.
    /// </summary>
    public async Task StopAsync()
    {
        LocalHttpServer server = Interlocked.Exchange(ref _server, null);
        if (server != null)
            await server.DisposeAsync();
    }

    /// <summary>
    /// Starts the service again, at the same address.
    /// </summary>
    public void Start() => _server ??= LocalHttpServer.Start(HandleAsync, _port, HttpProtocols.Http2);

    public void SetDevices(params RgbGetConnectedDevicesResponse.Types.RgbDevice[] devices)
    {
        lock (_lock)
        {
            _devices.Clear();
            _devices.AddRange(devices);
        }
    }

    public static RgbGetConnectedDevicesResponse.Types.RgbDevice Device(ulong id, string serial, RgbDeviceType type = RgbDeviceType.FullSize, string model = "Wooting Two HE",
                                                                         RgbDeviceLayout layout = RgbDeviceLayout.Iso)
        => new() { Id = id, SerialNumber = serial, DeviceType = type, ModelName = model, LayoutType = layout, Rows = 6, Columns = 21 };

    private async Task HandleAsync(HttpContext context)
    {
        using MemoryStream body = new();
        await context.Request.Body.CopyToAsync(body);
        byte[] frame = body.ToArray();
        ReadOnlySpan<byte> message = frame.AsSpan(5, (int)BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(1)));

        // The path is /package.Service/Method
        string method = context.Request.Path.Value![(context.Request.Path.Value!.LastIndexOf('/') + 1)..];
        IMessage request = method switch
        {
            "GetConnectedDevices" => RgbGetConnectedDevicesRequest.Parser.ParseFrom(message),
            "Initialize" => RgbInitializeRequest.Parser.ParseFrom(message),
            "SetColors" => RgbSetColorsRequest.Parser.ParseFrom(message),
            "Close" => RgbCloseRequest.Parser.ParseFrom(message),
            _ => null
        };

        context.Response.ContentType = "application/grpc";
        try
        {
            byte[] data = Handle(method, request).ToByteArray();
            byte[] reply = new byte[5 + data.Length];
            BinaryPrimitives.WriteUInt32BigEndian(reply.AsSpan(1), (uint)data.Length);
            data.CopyTo(reply, 5);

            await context.Response.Body.WriteAsync(reply);
            context.Response.AppendTrailer("grpc-status", "0");
        }
        catch (RpcException ex)
        {
            context.Response.AppendTrailer("grpc-status", ((int)ex.StatusCode).ToString(CultureInfo.InvariantCulture));
            context.Response.AppendTrailer("grpc-message", ex.Status.Detail);
        }
    }

    private IMessage Handle(string method, IMessage request)
    {
        switch (request)
        {
            case RgbGetConnectedDevicesRequest:
                Calls.Enqueue(new Call(method, 0, null));
                RgbGetConnectedDevicesResponse response = new();
                lock (_lock)
                    response.Devices.Add(_devices);
                return response;

            case RgbInitializeRequest initialize:
                Calls.Enqueue(new Call(method, initialize.Id, null));
                if (RefusesControl || (initialize.Id == LostDevice)) throw new RpcException(new Status(StatusCode.NotFound, "Unknown device."));

                return new RgbInitializeResponse();

            case RgbSetColorsRequest setColors:
                Calls.Enqueue(new Call(method, setColors.Id, setColors.Colors.ToByteArray()));
                return new RgbSetColorsResponse();

            case RgbCloseRequest close:
                Calls.Enqueue(new Call(method, close.Id, null));
                return new RgbCloseResponse();

            default:
                throw new RpcException(new Status(StatusCode.Unimplemented, method));
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    #endregion

    public sealed record Call(string Method, ulong Id, byte[] Colors);
}
