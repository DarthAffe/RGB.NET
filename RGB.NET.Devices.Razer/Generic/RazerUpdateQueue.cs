using System;
using System.Runtime.InteropServices;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing a Razer-SDK endpoint with custom effects.
/// </summary>
/// <remarks>
/// The colors of the effect live in one native buffer per queue, only the changed LEDs are written to it.
/// </remarks>
internal sealed unsafe class RazerUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly _RazerSDK _sdk;
    private readonly RazerEndpointType _endpoint;
    private readonly uint* _effect;
    private Guid? _lastEffect;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RazerUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="sdk">The SDK used to create the effects.</param>
    /// <param name="endpoint">The endpoint written by this queue.</param>
    internal RazerUpdateQueue(DeviceUpdateLoop loop, _RazerSDK sdk, RazerEndpointType endpoint)
        : base(loop)
    {
        this._sdk = sdk;
        this._endpoint = endpoint;

        // diogotr7: the keyboard effect is followed by the "keys" of the Keyboard::v2 struct, they stay 0 but the SDK expects the size
        int ledCount = GetLedCount(endpoint);
        int length = endpoint is RazerEndpointType.Keyboard or RazerEndpointType.LaptopKeyboard ? ledCount * 2 : ledCount;
        _effect = (uint*)NativeMemory.AllocZeroed((nuint)length, sizeof(uint));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the number of LEDs the effect of the specified endpoint contains.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The number of LEDs.</returns>
    internal static int GetLedCount(RazerEndpointType endpoint)
        => endpoint switch
        {
            RazerEndpointType.Keyboard or RazerEndpointType.LaptopKeyboard => _Defines.KEYBOARD_MAX_LEDS,
            RazerEndpointType.Mouse => _Defines.MOUSE_MAX_LEDS,
            RazerEndpointType.Headset => _Defines.HEADSET_MAX_LEDS,
            RazerEndpointType.Mousepad => _Defines.MOUSEPAD_MAX_LEDS,
            RazerEndpointType.Keypad => _Defines.KEYPAD_MAX_LEDS,
            RazerEndpointType.ChromaLink => _Defines.CHROMALINK_MAX_LEDS,
            _ => throw new ArgumentOutOfRangeException(nameof(endpoint), endpoint, "The Razer-SDK does not support this endpoint.")
        };

    /// <summary>
    /// Converts the specified color to the 0x00BBGGRR format of the SDK.
    /// </summary>
    /// <param name="color">The color to convert.</param>
    /// <returns>The converted color.</returns>
    internal static uint ToRazerColor(in Color color) => color.R8 | ((uint)color.G8 << 8) | ((uint)color.B8 << 16);

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
            _effect[update.Key] = ToRazerColor(update.Color);

        Guid effectId;
        RazerError error = _sdk.CreateEffect(_endpoint, _effect, &effectId);
        if (error != RazerError.Success) return GetResult(error);

        error = _sdk.SetEffect(effectId);
        if (error != RazerError.Success)
        {
            _sdk.DeleteEffect(effectId);
            return GetResult(error);
        }

        if (_lastEffect is Guid lastEffect)
            _sdk.DeleteEffect(lastEffect);

        _lastEffect = effectId;
        return UpdateResult.Ok;
    }

    private static UpdateResult GetResult(RazerError error)
        => error switch
        {
            RazerError.ServiceNotActive or RazerError.NotValidState => UpdateResult.SessionLost,
            _ => UpdateResult.Retry
        };

    /// <inheritdoc />
    /// <remarks>
    /// The effects of the old session are gone with it, so they are not deleted.
    /// </remarks>
    protected override void OnRebind() => _lastEffect = null;

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_lastEffect is Guid lastEffect)
        {
            _sdk.DeleteEffect(lastEffect);
            _lastEffect = null;
        }

        NativeMemory.Free(_effect);
    }

    #endregion
}
