using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Corsair.Native;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the LEDs of a Corsair-device.
/// </summary>
/// <remarks>
/// Only the changed LEDs are written. Devices connected to a channel have their own queue, but share the SDK id with their controller.
/// </remarks>
internal sealed unsafe class CorsairUpdateQueue : UpdateQueue<CorsairLedId>
{
    #region Properties & Fields

    private readonly _CUESDK _sdk;
    private readonly CorsairControl _control;
    private readonly string _sdkDeviceId;
    private readonly _CorsairLedColor[] _colors;

    // converted once, the SDK takes it with every write
    private _CorsairString _deviceId;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="sdk">The SDK used to write the LEDs.</param>
    /// <param name="control">The control over the iCUE devices. The device is released from it when the queue is disposed.</param>
    /// <param name="descriptor">The description of the device.</param>
    internal CorsairUpdateQueue(DeviceUpdateLoop loop, _CUESDK sdk, CorsairControl control, CorsairDeviceDescriptor descriptor)
        : base(loop)
    {
        this._sdk = sdk;
        this._control = control;
        this._sdkDeviceId = descriptor.SdkDeviceId;

        _deviceId = _CorsairString.From(descriptor.SdkDeviceId);
        _colors = new _CorsairLedColor[descriptor.LedMapping.Count];
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<CorsairLedId> batch)
    {
        int count = 0;
        foreach (LedUpdate<CorsairLedId> update in batch.Changed)
            _colors[count++] = new _CorsairLedColor(update.Key, update.Color.R8, update.Color.G8, update.Color.B8, byte.MaxValue);

        if (count == 0) return UpdateResult.Ok;

        CorsairError error;
        fixed (_CorsairString* deviceId = &_deviceId)
        fixed (_CorsairLedColor* colors = _colors)
            error = _sdk.SetLedColors(deviceId, count, colors);

        return GetResult(error);
    }

    private UpdateResult GetResult(CorsairError error)
    {
        switch (error)
        {
            case CorsairError.Success:
                return UpdateResult.Ok;

            case CorsairError.NotConnected:
                return UpdateResult.SessionLost;

            case CorsairError.DeviceNotFound:
                return UpdateResult.DeviceGone;

            case CorsairError.NoControl:
                // another application took it, it's requested again when the device is rebound
                _control.Invalidate(_sdkDeviceId);
                return UpdateResult.Retry;

            default:
                return UpdateResult.Retry;
        }
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _control.Release(_sdkDeviceId);

    #endregion
}
