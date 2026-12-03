#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using System.Threading;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.CoolerMaster.Native;

/// <summary>
/// Represents the functions of a loaded Cooler Master SDK.
/// </summary>
/// <remarks>
/// The SDK is not documented to be thread-safe, but the watcher and the update-loop call it from different threads, so every call is serialized.
/// </remarks>
internal sealed unsafe class _CoolerMasterSDK
{
    #region Properties & Fields

    private readonly Lock _lock = new();

    private readonly delegate* unmanaged[Cdecl]<int> _getSdkVersion;
    private readonly delegate* unmanaged[Cdecl]<CoolerMasterDevicesIndexes, byte> _isDevicePlug;
    private readonly delegate* unmanaged[Cdecl]<CoolerMasterDevicesIndexes, CoolerMasterPhysicalKeyboardLayout> _getDeviceLayout;
    private readonly delegate* unmanaged[Cdecl]<byte, CoolerMasterDevicesIndexes, byte> _enableLedControl;
    private readonly delegate* unmanaged[Cdecl]<_CoolerMasterColorMatrix, CoolerMasterDevicesIndexes, byte> _setAllLedColor;

    /// <summary>
    /// Gets the library the functions are loaded from.
    /// </summary>
    internal NativeLibraryHandle Library { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="_CoolerMasterSDK"/> class.
    /// </summary>
    /// <param name="library">The loaded SDK.</param>
    /// <exception cref="EntryPointNotFoundException">A function is missing in the library.</exception>
    internal _CoolerMasterSDK(NativeLibraryHandle library)
    {
        this.Library = library;

        _getSdkVersion = (delegate* unmanaged[Cdecl]<int>)library.GetExport("GetCM_SDK_DllVer");
        _isDevicePlug = (delegate* unmanaged[Cdecl]<CoolerMasterDevicesIndexes, byte>)library.GetExport("IsDevicePlug");
        _getDeviceLayout = (delegate* unmanaged[Cdecl]<CoolerMasterDevicesIndexes, CoolerMasterPhysicalKeyboardLayout>)library.GetExport("GetDeviceLayout");
        _enableLedControl = (delegate* unmanaged[Cdecl]<byte, CoolerMasterDevicesIndexes, byte>)library.GetExport("EnableLedControl");
        _setAllLedColor = (delegate* unmanaged[Cdecl]<_CoolerMasterColorMatrix, CoolerMasterDevicesIndexes, byte>)library.GetExport("SetAllLedColor");
    }

    #endregion

    #region Methods

    /// <summary>
    /// CM-SDK: gets the version of the SDK.
    /// </summary>
    internal int GetSdkVersion()
    {
        lock (_lock)
            return _getSdkVersion();
    }

    /// <summary>
    /// CM-SDK: checks if the device is plugged in.
    /// </summary>
    internal bool IsDevicePlugged(CoolerMasterDevicesIndexes devIndex)
    {
        lock (_lock)
            return _isDevicePlug(devIndex) != 0;
    }

    /// <summary>
    /// CM-SDK: gets the physical layout of a keyboard.
    /// </summary>
    internal CoolerMasterPhysicalKeyboardLayout GetDeviceLayout(CoolerMasterDevicesIndexes devIndex)
    {
        lock (_lock)
            return _getDeviceLayout(devIndex);
    }

    /// <summary>
    /// CM-SDK: takes the control over the LEDs of the device or gives it back.
    /// </summary>
    internal bool EnableLedControl(bool value, CoolerMasterDevicesIndexes devIndex)
    {
        lock (_lock)
            return _enableLedControl(value ? (byte)1 : (byte)0, devIndex) != 0;
    }

    /// <summary>
    /// CM-SDK: sets the color of every LED of the device.
    /// </summary>
    internal bool SetAllLedColor(in _CoolerMasterColorMatrix colorMatrix, CoolerMasterDevicesIndexes devIndex)
    {
        lock (_lock)
            return _setAllLedColor(colorMatrix, devIndex) != 0;
    }

    #endregion
}
