using RGB.NET.Core.Provider;
using RGB.NET.Devices.Logitech.Native;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the single-color devices of the SDK.
/// </summary>
internal sealed class LogitechPerDeviceUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly _LogitechGSDK _sdk;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LogitechPerDeviceUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue. The SDK has one target device for all calls, so all queues have to share it.</param>
    /// <param name="sdk">The SDK used to write the color.</param>
    internal LogitechPerDeviceUpdateQueue(DeviceUpdateLoop loop, _LogitechGSDK sdk)
        : base(loop, _LogitechGSDK.COLOR_RESOLUTION)
    {
        this._sdk = sdk;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        if (batch.Changed.IsEmpty) return UpdateResult.Ok;
        if (!_sdk.SetTargetDevice(LogitechDeviceCaps.DeviceRGB)) return UpdateResult.SessionLost;

        // Like the keys, a failed write does not tell whether the device is gone
        _sdk.SetLighting(batch.Changed[^1].Color);

        return UpdateResult.Ok;
    }

    #endregion
}
