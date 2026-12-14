#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Logitech.Native;

/// <summary>
/// Represents the functions of a loaded Logitech LED SDK.
/// </summary>
/// <remarks>
/// The SDK returns C++ bools, which are one byte.
/// </remarks>
internal sealed unsafe class _LogitechGSDK
{
    #region Constants

    /// <summary>
    /// The SDK takes colors as percentages.
    /// </summary>
    internal const int COLOR_RESOLUTION = 100;

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<byte> _init;
    private readonly delegate* unmanaged[Cdecl]<void> _shutdown;
    private readonly delegate* unmanaged[Cdecl]<int, byte> _setTargetDevice;
    private readonly delegate* unmanaged[Cdecl]<byte> _saveCurrentLighting;
    private readonly delegate* unmanaged[Cdecl]<byte> _restoreLighting;
    private readonly delegate* unmanaged[Cdecl]<int, int, int, byte> _setLighting;
    private readonly delegate* unmanaged[Cdecl]<int, int, int, int, byte> _setLightingForKeyWithKeyName;
    private readonly delegate* unmanaged[Cdecl]<int, int, int, int, int, byte> _setLightingForTargetZone;

    /// <summary>
    /// Gets the library the functions are loaded from.
    /// </summary>
    internal NativeLibraryHandle Library { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="_LogitechGSDK"/> class.
    /// </summary>
    /// <param name="library">The loaded SDK.</param>
    /// <exception cref="EntryPointNotFoundException">A function is missing in the library.</exception>
    internal _LogitechGSDK(NativeLibraryHandle library)
    {
        this.Library = library;

        _init = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("LogiLedInit");
        _shutdown = (delegate* unmanaged[Cdecl]<void>)library.GetExport("LogiLedShutdown");
        _setTargetDevice = (delegate* unmanaged[Cdecl]<int, byte>)library.GetExport("LogiLedSetTargetDevice");
        _saveCurrentLighting = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("LogiLedSaveCurrentLighting");
        _restoreLighting = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("LogiLedRestoreLighting");
        _setLighting = (delegate* unmanaged[Cdecl]<int, int, int, byte>)library.GetExport("LogiLedSetLighting");
        _setLightingForKeyWithKeyName = (delegate* unmanaged[Cdecl]<int, int, int, int, byte>)library.GetExport("LogiLedSetLightingForKeyWithKeyName");
        _setLightingForTargetZone = (delegate* unmanaged[Cdecl]<int, int, int, int, int, byte>)library.GetExport("LogiLedSetLightingForTargetZone");
    }

    #endregion

    #region Methods

    internal bool Init() => _init() != 0;

    internal void Shutdown() => _shutdown();

    internal bool SetTargetDevice(LogitechDeviceCaps targetDevice) => _setTargetDevice((int)targetDevice) != 0;

    internal bool SaveCurrentLighting() => _saveCurrentLighting() != 0;

    internal bool RestoreLighting() => _restoreLighting() != 0;

    internal bool SetLighting(in Color color) => _setLighting(ToPercentage(color.R), ToPercentage(color.G), ToPercentage(color.B)) != 0;

    internal bool SetLightingForKeyWithKeyName(int keyName, in Color color)
        => _setLightingForKeyWithKeyName(keyName, ToPercentage(color.R), ToPercentage(color.G), ToPercentage(color.B)) != 0;

    internal bool SetLightingForTargetZone(LogitechDeviceType deviceType, int zone, in Color color)
        => _setLightingForTargetZone((int)deviceType, zone, ToPercentage(color.R), ToPercentage(color.G), ToPercentage(color.B)) != 0;

    /// <summary>
    /// Converts the specified color channel to the percentage the SDK takes.
    /// </summary>
    /// <param name="value">The channel, from 0 to 1.</param>
    /// <returns>The percentage, from 0 to 100.</returns>
    internal static int ToPercentage(float value) => (int)MathF.Round(value * COLOR_RESOLUTION);

    #endregion
}
