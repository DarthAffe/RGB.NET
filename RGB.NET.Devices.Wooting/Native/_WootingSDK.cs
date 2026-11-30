#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using System.Collections.Immutable;
using System.Threading;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Wooting.Native;

/// <summary>
/// Represents the functions of a loaded Wooting SDK.
/// </summary>
/// <remarks>
/// The SDK keeps the selected device in a global, so every call is serialized and a write selects its device first.
/// It only looks for devices while none is connected, and a single failed write closes all of them. After that the session has to be connected again,
/// so nothing touches the SDK until then: it would look for the devices on its own and give them new indexes.
/// </remarks>
internal sealed unsafe class _WootingSDK
{
    #region Constants

    /// <summary>
    /// The size of the color buffer taken by <c>wooting_rgb_array_set_full</c>: RGB for every key of the color matrix, row by row.
    /// </summary>
    internal const int COLOR_BUFFER_SIZE = WootingLedMappings.ROWS * WootingLedMappings.COLUMNS * 3;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();

    private readonly delegate* unmanaged[Cdecl]<byte> _keyboardConnected;
    private readonly delegate* unmanaged[Cdecl]<byte> _getDeviceCount;
    private readonly delegate* unmanaged[Cdecl]<byte, byte> _selectDevice;
    private readonly delegate* unmanaged[Cdecl]<_WootingDeviceInfo*> _getDeviceInfo;
    private readonly delegate* unmanaged[Cdecl]<byte*, byte> _arraySetFull;
    private readonly delegate* unmanaged[Cdecl]<byte> _arrayUpdateKeyboard;
    private readonly delegate* unmanaged[Cdecl]<byte> _resetRgb;
    private readonly delegate* unmanaged[Cdecl]<byte> _close;

    private bool _isConnected;
    private ImmutableArray<WootingSdkDevice> _devices = [];
    private volatile int _session;

    /// <summary>
    /// Gets the library the functions are loaded from.
    /// </summary>
    internal NativeLibraryHandle Library { get; }

    /// <summary>
    /// Gets the number of the current session. The indexes of the devices are only valid in the session they were found in.
    /// </summary>
    internal int Session => _session;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="_WootingSDK"/> class.
    /// </summary>
    /// <param name="library">The loaded SDK.</param>
    /// <exception cref="EntryPointNotFoundException">A function is missing in the library.</exception>
    internal _WootingSDK(NativeLibraryHandle library)
    {
        this.Library = library;

        _keyboardConnected = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_kbd_connected");
        _getDeviceCount = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_usb_device_count");
        _selectDevice = (delegate* unmanaged[Cdecl]<byte, byte>)library.GetExport("wooting_usb_select_device");
        _getDeviceInfo = (delegate* unmanaged[Cdecl]<_WootingDeviceInfo*>)library.GetExport("wooting_rgb_device_info");
        _arraySetFull = (delegate* unmanaged[Cdecl]<byte*, byte>)library.GetExport("wooting_rgb_array_set_full");
        _arrayUpdateKeyboard = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_array_update_keyboard");
        _resetRgb = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_reset_rgb");
        _close = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_close");
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts a new session. The devices are looked for with the next <see cref="GetDevices"/>.
    /// </summary>
    internal void Connect()
    {
        lock (_lock)
        {
            _isConnected = true;
            _devices = [];
            _session++;
        }
    }

    /// <summary>
    /// Gets the connected devices. The SDK only looks for devices while none is connected, so devices plugged in later are only found in the next session.
    /// </summary>
    /// <returns>The devices with RGB, the last known ones after the session was lost.</returns>
    internal ImmutableArray<WootingSdkDevice> GetDevices()
    {
        lock (_lock)
        {
            if (!_isConnected) return _devices;
            if (_keyboardConnected() == 0) return _devices = [];

            byte count = _getDeviceCount();
            ImmutableArray<WootingSdkDevice>.Builder devices = ImmutableArray.CreateBuilder<WootingSdkDevice>(count);
            for (byte i = 0; i < count; i++)
            {
                // the result isn't used, older SDKs return nothing
                _selectDevice(i);

                WootingSdkDevice? device = WootingSdkDevice.From(i, _getDeviceInfo());
                if (device != null)
                    devices.Add(device);
            }

            return _devices = devices.DrainToImmutable();
        }
    }

    /// <summary>
    /// Writes the colors of all keys of the specified device.
    /// </summary>
    /// <param name="deviceIndex">The index of the device.</param>
    /// <param name="colors">The colors as described by <see cref="COLOR_BUFFER_SIZE"/>.</param>
    /// <returns><c>true</c> if the colors were written; <c>false</c> if the session is lost.</returns>
    internal bool Write(byte deviceIndex, ReadOnlySpan<byte> colors)
    {
        if (colors.Length != COLOR_BUFFER_SIZE) throw new ArgumentException($"The color buffer needs {COLOR_BUFFER_SIZE} bytes.", nameof(colors));

        lock (_lock)
        {
            if (!_isConnected) return false;

            _selectDevice(deviceIndex);
            fixed (byte* colorsPtr = colors)
                if ((_arraySetFull(colorsPtr) != 0) && (_arrayUpdateKeyboard() != 0))
                    return true;

            _isConnected = false;
            return false;
        }
    }

    /// <summary>
    /// Restores the colors the specified device had before it was written. Devices of another session or that the SDK doesn't know are skipped.
    /// </summary>
    /// <param name="deviceIndex">The index of the device.</param>
    /// <param name="session">The session the index is from.</param>
    internal void Reset(byte deviceIndex, int session)
    {
        lock (_lock)
        {
            if (!_isConnected || (session != _session) || (deviceIndex >= _devices.Length)) return;

            _selectDevice(deviceIndex);
            if (_resetRgb() == 0)
                _isConnected = false;
        }
    }

    /// <summary>
    /// Restores the colors of all devices and closes them. The session ends.
    /// </summary>
    internal void Close()
    {
        lock (_lock)
        {
            _close();

            _isConnected = false;
            _devices = [];
        }
    }

    #endregion
}
