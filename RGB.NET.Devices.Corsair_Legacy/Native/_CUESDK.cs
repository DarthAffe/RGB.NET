#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.CorsairLegacy.Native;

/// <summary>
/// Represents the functions of a loaded CUE-SDK.
/// </summary>
/// <remarks>
/// The SDK returns C++ bools, which are one byte.
/// </remarks>
internal sealed unsafe class _CUESDK
{
    #region Constants

    /// <summary>
    /// CUE-SDK: maximum length of the device id, including the terminating null
    /// </summary>
    internal const int CORSAIR_DEVICE_ID_MAX = 128;

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<_CorsairProtocolDetails> _performProtocolHandshake;
    private readonly delegate* unmanaged[Cdecl]<CorsairError> _getLastError;
    private readonly delegate* unmanaged[Cdecl]<int, byte> _setLayerPriority;
    private readonly delegate* unmanaged[Cdecl]<int> _getDeviceCount;
    private readonly delegate* unmanaged[Cdecl]<int, _CorsairDeviceInfo*> _getDeviceInfo;
    private readonly delegate* unmanaged[Cdecl]<int, _CorsairLedPositions*> _getLedPositionsByDeviceIndex;
    private readonly delegate* unmanaged[Cdecl]<int, int, _CorsairLedColor*, byte> _setLedsColorsBufferByDeviceIndex;
    private readonly delegate* unmanaged[Cdecl]<byte> _setLedsColorsFlushBuffer;

    /// <summary>
    /// Gets the library the functions are loaded from.
    /// </summary>
    internal NativeLibraryHandle Library { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="_CUESDK"/> class.
    /// </summary>
    /// <param name="library">The loaded SDK.</param>
    /// <exception cref="EntryPointNotFoundException">A function is missing in the library.</exception>
    internal _CUESDK(NativeLibraryHandle library)
    {
        this.Library = library;

        _performProtocolHandshake = (delegate* unmanaged[Cdecl]<_CorsairProtocolDetails>)library.GetExport("CorsairPerformProtocolHandshake");
        _getLastError = (delegate* unmanaged[Cdecl]<CorsairError>)library.GetExport("CorsairGetLastError");
        _setLayerPriority = (delegate* unmanaged[Cdecl]<int, byte>)library.GetExport("CorsairSetLayerPriority");
        _getDeviceCount = (delegate* unmanaged[Cdecl]<int>)library.GetExport("CorsairGetDeviceCount");
        _getDeviceInfo = (delegate* unmanaged[Cdecl]<int, _CorsairDeviceInfo*>)library.GetExport("CorsairGetDeviceInfo");
        _getLedPositionsByDeviceIndex = (delegate* unmanaged[Cdecl]<int, _CorsairLedPositions*>)library.GetExport("CorsairGetLedPositionsByDeviceIndex");
        _setLedsColorsBufferByDeviceIndex = (delegate* unmanaged[Cdecl]<int, int, _CorsairLedColor*, byte>)library.GetExport("CorsairSetLedsColorsBufferByDeviceIndex");
        _setLedsColorsFlushBuffer = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("CorsairSetLedsColorsFlushBuffer");
    }

    #endregion

    #region Methods

    /// <summary>
    /// CUE-SDK: checks file and protocol version of CUE to understand which of SDK functions can be used with this version of CUE.
    /// </summary>
    internal _CorsairProtocolDetails PerformProtocolHandshake() => _performProtocolHandshake();

    /// <summary>
    /// CUE-SDK: returns last error that occured while using any of Corsair* functions.
    /// </summary>
    internal CorsairError GetLastError() => _getLastError();

    /// <summary>
    /// CUE-SDK: set layer priority for this shared client.
    /// By default CUE has priority of 127 and all shared clients have priority of 128 if they don’t call this function.
    /// Layers with higher priority value are shown on top of layers with lower priority.
    /// </summary>
    internal bool SetLayerPriority(int priority) => _setLayerPriority(priority) != 0;

    /// <summary>
    /// CUE-SDK: returns number of connected Corsair devices that support lighting control.
    /// </summary>
    internal int GetDeviceCount() => _getDeviceCount();

    /// <summary>
    /// CUE-SDK: returns information about device at provided index. The memory is owned by the SDK.
    /// </summary>
    internal _CorsairDeviceInfo* GetDeviceInfo(int deviceIndex) => _getDeviceInfo(deviceIndex);

    /// <summary>
    /// CUE-SDK: provides list of keyboard or mousepad LEDs with their physical positions. The memory is owned by the SDK.
    /// </summary>
    internal _CorsairLedPositions* GetLedPositionsByDeviceIndex(int deviceIndex) => _getLedPositionsByDeviceIndex(deviceIndex);

    /// <summary>
    /// CUE-SDK: set specified LEDs to some colors.
    /// This function set LEDs colors in the buffer which is written to the devices via CorsairSetLedsColorsFlushBuffer.
    /// This function does not take logical layout into account.
    /// </summary>
    internal bool SetLedsColorsBufferByDeviceIndex(int deviceIndex, int size, _CorsairLedColor* ledsColors) => _setLedsColorsBufferByDeviceIndex(deviceIndex, size, ledsColors) != 0;

    /// <summary>
    /// CUE-SDK: writes to the devices LEDs colors buffer which is previously filled by the CorsairSetLedsColorsBufferByDeviceIndex function.
    /// This function executes synchronously.
    /// </summary>
    internal bool SetLedsColorsFlushBuffer() => _setLedsColorsFlushBuffer() != 0;

    #endregion
}
