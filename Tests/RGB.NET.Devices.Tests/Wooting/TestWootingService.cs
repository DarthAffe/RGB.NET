using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using WootingRgbSdk;

namespace RGB.NET.Devices.Tests.Wooting;

/// <summary>
/// Represents a fake Wooting RGB gRPC-service. It answers the calls of the provider without a network.
/// </summary>
internal sealed class TestWootingService
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly List<RgbGetConnectedDevicesResponse.Types.RgbDevice> _devices = [];
    private int _connectionCount;

    /// <summary>
    /// Gets the calls in the order they were made.
    /// </summary>
    public ConcurrentQueue<Call> Calls { get; } = new();

    /// <summary>
    /// Gets or sets the status the calls of the specified method and device id fail with. If it returns <c>null</c> the call succeeds.
    /// </summary>
    public Func<string, ulong, StatusCode?> Fail { get; set; } = (_, _) => null;

    /// <summary>
    /// Gets the number of invokers created, one per session.
    /// </summary>
    public int ConnectionCount => _connectionCount;

    #endregion

    #region Methods

    public void SetDevices(params RgbGetConnectedDevicesResponse.Types.RgbDevice[] devices)
    {
        lock (_lock)
        {
            _devices.Clear();
            _devices.AddRange(devices);
        }
    }

    public CallInvoker CreateInvoker()
    {
        Interlocked.Increment(ref _connectionCount);
        return new Invoker(this);
    }

    public static RgbGetConnectedDevicesResponse.Types.RgbDevice Device(ulong id, string serial, RgbDeviceType type = RgbDeviceType.FullSize, string model = "Wooting Two HE",
                                                                         RgbDeviceLayout layout = RgbDeviceLayout.Iso)
        => new() { Id = id, SerialNumber = serial, DeviceType = type, ModelName = model, LayoutType = layout, Rows = 6, Columns = 21 };

    private object Handle(string method, object request)
    {
        ulong id = request switch
        {
            RgbInitializeRequest initialize => initialize.Id,
            RgbSetColorsRequest setColors => setColors.Id,
            RgbCloseRequest close => close.Id,
            _ => 0
        };

        StatusCode? status = Fail(method, id);
        if (status != null) throw new RpcException(new Status(status.Value, "test"));

        switch (request)
        {
            case RgbGetConnectedDevicesRequest:
                Calls.Enqueue(new Call(method, id, null));
                RgbGetConnectedDevicesResponse response = new();
                lock (_lock)
                    response.Devices.Add(_devices);
                return response;

            case RgbInitializeRequest:
                Calls.Enqueue(new Call(method, id, null));
                return new RgbInitializeResponse();

            case RgbSetColorsRequest setColors:
                Calls.Enqueue(new Call(method, id, setColors.Colors.ToByteArray()));
                return new RgbSetColorsResponse();

            case RgbCloseRequest:
                Calls.Enqueue(new Call(method, id, null));
                return new RgbCloseResponse();

            default:
                throw new RpcException(new Status(StatusCode.Unimplemented, method));
        }
    }

    #endregion

    #region Types

    public sealed record Call(string Method, ulong Id, byte[] Colors);

    private sealed class Invoker(TestWootingService service) : CallInvoker
    {
        public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string host, CallOptions options, TRequest request)
            => (TResponse)service.Handle(method.Name, request);

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string host, CallOptions options, TRequest request)
        {
            Task<TResponse> response;
            try
            {
                response = Task.FromResult((TResponse)service.Handle(method.Name, request));
            }
            catch (Exception ex)
            {
                response = Task.FromException<TResponse>(ex);
            }

            return new AsyncUnaryCall<TResponse>(response, Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
        }

        public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string host, CallOptions options, TRequest request)
            => throw new NotSupportedException();

        public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string host, CallOptions options)
            => throw new NotSupportedException();

        public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string host, CallOptions options)
            => throw new NotSupportedException();
    }

    #endregion
}
