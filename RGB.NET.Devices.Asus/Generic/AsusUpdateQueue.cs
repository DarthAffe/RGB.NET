using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Asus.Native;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue performing updates for asus devices.
/// </summary>
/// <remarks>
/// The lights of the device are resolved once and rebound to the ones of the new session after the Aura service was restarted.
/// </remarks>
internal sealed class AsusUpdateQueue : UpdateQueue<AsusLedKey>
{
    #region Constants

    private const int RPC_E_DISCONNECTED = unchecked((int)0x80010108);
    private const int RPC_S_SERVER_UNAVAILABLE = unchecked((int)0x800706BA);
    private const int RPC_S_CALL_FAILED = unchecked((int)0x800706BE);
    private const int CO_E_OBJNOTCONNECTED = unchecked((int)0x800401FD);

    #endregion

    #region Properties & Fields

    private volatile Target _target;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="AsusUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="descriptor">The description of the device.</param>
    internal AsusUpdateQueue(DeviceUpdateLoop loop, AsusDeviceDescriptor descriptor)
        : base(loop)
    {
        _target = Target.Create(descriptor);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Writes to the SDK-device of the specified description from now on.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    internal void Bind(AsusDeviceDescriptor descriptor) => _target = Target.Create(descriptor);

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<AsusLedKey> batch)
    {
        // A heartbeat applies the unchanged colors, a restarted Aura service is only noticed by a failing call
        if (batch.Changed.IsEmpty && !batch.IsHeartbeat) return UpdateResult.Ok;

        Target target = _target;
        try
        {
            foreach (LedUpdate<AsusLedKey> update in batch.Changed)
            {
                if (!target.Lights.TryGetValue(update.Key, out IAuraRgbLight? light)) continue;

                light.put_Red(update.Color.R8);
                light.put_Green(update.Color.G8);
                light.put_Blue(update.Color.B8);
            }

            target.Device.Apply();
            return UpdateResult.Ok;
        }
        catch (COMException ex)
        {
            return GetResult(ex.HResult);
        }
    }

    /// <summary>
    /// Gets the result of a failed write.
    /// </summary>
    /// <param name="hResult">The HRESULT of the failed call.</param>
    /// <returns>The result.</returns>
    internal static UpdateResult GetResult(int hResult)
        => hResult switch
        {
            RPC_E_DISCONNECTED => UpdateResult.SessionLost,
            RPC_S_SERVER_UNAVAILABLE => UpdateResult.SessionLost,
            RPC_S_CALL_FAILED => UpdateResult.SessionLost,
            CO_E_OBJNOTCONNECTED => UpdateResult.SessionLost,

            _ => UpdateResult.Retry
        };

    #endregion

    private sealed class Target(IAuraSyncDevice device, FrozenDictionary<AsusLedKey, IAuraRgbLight> lights)
    {
        #region Properties & Fields

        public IAuraSyncDevice Device { get; } = device;
        public FrozenDictionary<AsusLedKey, IAuraRgbLight> Lights { get; } = lights;

        #endregion

        #region Methods

        public static Target Create(AsusDeviceDescriptor descriptor)
        {
            IAuraSyncDevice device = descriptor.Device ?? throw new InvalidOperationException("The descriptor is not backed by a device of the ASUS-SDK.");
            IAuraRgbLightCollection lights = device.get_Lights();
            IAuraSyncKeyboard? keyboard = null;

            // Resolving a light is a call into the SDK, so it is only done once
            Dictionary<AsusLedKey, IAuraRgbLight> resolved = new(descriptor.Leds.Length);
            foreach ((_, AsusLedKey key) in descriptor.Leds)
            {
                if (key.Type == AsusLedType.Key)
                {
                    keyboard ??= (IAuraSyncKeyboard)device;
                    resolved[key] = keyboard.get_Key((ushort)key.Id);
                }
                else
                    resolved[key] = lights.get_Item(key.Id);
            }

            return new Target(device, resolved.ToFrozenDictionary());
        }

        #endregion
    }
}
