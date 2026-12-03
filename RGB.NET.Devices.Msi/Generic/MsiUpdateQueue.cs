using System.Runtime.InteropServices;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Msi.Native;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue performing updates for MSI devices.
/// </summary>
/// <remarks>
/// The SDK sets one LED per call, so only the changed LEDs are written.
/// </remarks>
internal sealed class MsiUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly _MsiSDK _sdk;

    // the type is passed to every call as BSTR, so it's allocated once instead of per LED
    private readonly nint _deviceType;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="MsiUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="sdk">The SDK used to write the LEDs.</param>
    /// <param name="descriptor">The description of the device.</param>
    internal MsiUpdateQueue(DeviceUpdateLoop loop, _MsiSDK sdk, MsiDeviceDescriptor descriptor)
        : base(loop)
    {
        this._sdk = sdk;

        _deviceType = Marshal.StringToBSTR(descriptor.MsiDeviceType);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
        {
            int result = _sdk.SetLedColor(_deviceType, update.Key, update.Color.R8, update.Color.G8, update.Color.B8);
            if (result != _MsiSDK.MLAPI_OK)
                return GetResult(result);
        }

        return UpdateResult.Ok;
    }

    /// <summary>
    /// Gets the result of a failed write.
    /// </summary>
    /// <param name="errorCode">The error code returned by the SDK.</param>
    /// <returns>The result.</returns>
    internal static UpdateResult GetResult(int errorCode)
        => errorCode switch
        {
            _MsiSDK.MLAPI_OK => UpdateResult.Ok,

            // the SDK has to be initialized again
            _MsiSDK.MLAPI_NOT_INITIALIZED => UpdateResult.SessionLost,

            // an unplugged mouse is never read again, so it's retried until it's back
            _ => UpdateResult.Retry
        };

    /// <inheritdoc />
    protected override void OnDisposed() => Marshal.FreeBSTR(_deviceType);

    #endregion
}
