using System;
using Google.Protobuf;
using Grpc.Core;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using WootingRgbSdk;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue performing updates for Wooting devices through the Wooting RGB gRPC-service.
/// </summary>
/// <remarks>
/// The service only takes the whole color matrix, so the changed LEDs are written into the matrix of the queue and the matrix is sent.
/// </remarks>
internal sealed class WootingGrpcUpdateQueue : UpdateQueue<int>
{
    #region Constants

    // RGBA, the alpha is not used by the devices
    private const int BYTES_PER_LED = 4;

    #endregion

    #region Properties & Fields

    private readonly WootingGrpcDeviceProvider _provider;
    private readonly byte[] _colors = new byte[WootingLedMappings.ROWS * WootingLedMappings.COLUMNS * BYTES_PER_LED];
    private readonly RgbSetColorsRequest _request;

    private volatile Binding _binding;

    /// <summary>
    /// Gets the id the service uses for the device.
    /// </summary>
    internal ulong ServiceId => _binding.ServiceId;

    /// <summary>
    /// Gets a bool indicating whether the device is bound in the current session of the provider.
    /// </summary>
    internal bool IsBound => _binding.Session == _provider.Session;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WootingGrpcUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="provider">The provider holding the connection to the service.</param>
    /// <param name="serviceId">The id the service uses for the device in the current session.</param>
    internal WootingGrpcUpdateQueue(DeviceUpdateLoop loop, WootingGrpcDeviceProvider provider, ulong serviceId)
        : base(loop)
    {
        this._provider = provider;
        this._binding = new Binding(serviceId, provider.Session);

        // The request reads the colors when it is sent, the writes of a queue never overlap
        _request = new RgbSetColorsRequest { Colors = UnsafeByteOperations.UnsafeWrap(_colors) };
    }

    #endregion

    #region Methods

    /// <summary>
    /// Lets the queue write the device with the specified id of the current session.
    /// </summary>
    /// <param name="serviceId">The id the service uses for the device.</param>
    internal void Bind(ulong serviceId) => _binding = new Binding(serviceId, _provider.Session);

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
        {
            int offset = update.Key * BYTES_PER_LED;
            Color color = update.Color;
            _colors[offset] = color.R8;
            _colors[offset + 1] = color.G8;
            _colors[offset + 2] = color.B8;
        }

        try
        {
            _request.Id = ServiceId;
            _provider.Client.SetColors(_request, _provider.CreateCallOptions());
            return UpdateResult.Ok;
        }
        catch (RpcException ex)
        {
            return ex.StatusCode switch
            {
                StatusCode.Unavailable => UpdateResult.SessionLost,
                StatusCode.NotFound => UpdateResult.DeviceGone,
                _ => UpdateResult.Retry
            };
        }
        catch (InvalidOperationException)
        {
            return UpdateResult.SessionLost;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The service restores the colors of the device. Devices of an earlier session might have another id now, so they are left alone.
    /// </remarks>
    protected override void OnDisposed()
    {
        if (IsBound)
            _provider.ReturnControl(ServiceId);
    }

    #endregion

    private sealed record Binding(ulong ServiceId, int Session);
}
