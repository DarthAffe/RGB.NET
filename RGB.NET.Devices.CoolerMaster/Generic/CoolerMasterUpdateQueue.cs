using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.CoolerMaster.Native;

namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue performing updates for cooler master devices.
/// </summary>
/// <remarks>
/// The SDK only takes the whole color matrix, so the changed LEDs are written into the matrix of the queue and the matrix is sent.
/// </remarks>
internal sealed class CoolerMasterUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly CoolerMasterDeviceProvider _provider;
    private readonly _CoolerMasterSDK _sdk;
    private readonly CoolerMasterDevicesIndexes _deviceIndex;

    private _CoolerMasterColorMatrix _matrix;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CoolerMasterUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="provider">The provider controlling the LEDs of the device. It gets the control back when the queue is disposed.</param>
    /// <param name="sdk">The SDK used to write the LEDs.</param>
    /// <param name="deviceIndex">The index of the device.</param>
    internal CoolerMasterUpdateQueue(DeviceUpdateLoop loop, CoolerMasterDeviceProvider provider, _CoolerMasterSDK sdk, CoolerMasterDevicesIndexes deviceIndex)
        : base(loop)
    {
        this._provider = provider;
        this._sdk = sdk;
        this._deviceIndex = deviceIndex;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
            _matrix[update.Key] = new _CoolerMasterKeyColor(update.Color.R8, update.Color.G8, update.Color.B8);

        if (_sdk.SetAllLedColor(_matrix, _deviceIndex)) return UpdateResult.Ok;

        // the SDK only reports that it failed, an unplugged device is told apart by asking for it
        return _sdk.IsDevicePlugged(_deviceIndex) ? UpdateResult.Retry : UpdateResult.DeviceGone;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _provider.ReturnControl(_sdk, _deviceIndex);

    #endregion
}
