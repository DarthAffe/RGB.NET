#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using System.Collections.Immutable;
using System.Threading;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Wooting.Native;

/// <summary>
/// Represents the functions of a loaded Wooting-SDK.
/// </summary>
/// <remarks>
/// The SDK keeps the selected device in a global, so every call is serialized and a write selects its device first.
/// It only looks for devices while none is connected, and a single failed write closes all of them. After that nothing is written until
/// <see cref="GetDevices"/> looked for them again: the SDK would do it on its own and give them new indexes.
/// </remarks>
internal sealed unsafe class _WootingSDK
{
    #region Constants

    /// <summary>
    /// The size of the color buffer taken by <c>wooting_rgb_array_set_full</c>: RGB for every key of the color matrix, row by row.
    /// </summary>
    internal const int COLOR_BUFFER_SIZE = WootingLedMappings.ROWS * WootingLedMappings.COLUMNS * 3;

    private const byte GET_CURRENT_KEYBOARD_PROFILE_INDEX = 11;

    // Only the start of the response is needed. The SDK copies as much as it is asked for, older devices only have 128 bytes
    private const int FEATURE_RESPONSE_SIZE = 16;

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

    // Older SDKs might not have it
    private readonly delegate* unmanaged[Cdecl]<byte*, nuint, byte, byte, byte, byte, byte, int> _sendFeatureWithResponse;
    private readonly byte[] _featureResponse = new byte[FEATURE_RESPONSE_SIZE];

    private readonly Action _onDevicesChanged;

    private bool _isConnected;
    private bool _areDevicesClosed;
    private bool _isReleased;
    private ImmutableArray<WootingSdkDevice> _devices = [];

    /// <summary>
    /// Gets the library the functions are loaded from.
    /// </summary>
    internal NativeLibraryHandle Library { get; }

    private volatile int _session;
    /// <summary>
    /// Gets the number of the current session. The indexes of the devices are only valid in the session they were found in, the SDK gives new ones when it looks for the devices again.
    /// </summary>
    internal int Session => _session;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="_WootingSDK"/> class.
    /// </summary>
    /// <param name="library">The loaded SDK.</param>
    /// <param name="onDevicesChanged">
    /// Called when the devices have to be looked for again with <see cref="GetDevices"/>: after a failed call closed all of them or a write used an index of an older session.
    /// </param>
    /// <exception cref="EntryPointNotFoundException">A function is missing in the library.</exception>
    internal _WootingSDK(NativeLibraryHandle library, Action onDevicesChanged)
    {
        this.Library = library;
        this._onDevicesChanged = onDevicesChanged;

        _keyboardConnected = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_kbd_connected");
        _getDeviceCount = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_usb_device_count");
        _selectDevice = (delegate* unmanaged[Cdecl]<byte, byte>)library.GetExport("wooting_usb_select_device");
        _getDeviceInfo = (delegate* unmanaged[Cdecl]<_WootingDeviceInfo*>)library.GetExport("wooting_rgb_device_info");
        _arraySetFull = (delegate* unmanaged[Cdecl]<byte*, byte>)library.GetExport("wooting_rgb_array_set_full");
        _arrayUpdateKeyboard = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_array_update_keyboard");
        _resetRgb = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_reset_rgb");
        _close = (delegate* unmanaged[Cdecl]<byte>)library.GetExport("wooting_rgb_close");

        if (library.TryGetExport("wooting_usb_send_feature_with_response", out nint sendFeatureWithResponse))
            _sendFeatureWithResponse = (delegate* unmanaged[Cdecl]<byte*, nuint, byte, byte, byte, byte, byte, int>)sendFeatureWithResponse;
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
            _areDevicesClosed = false;
            _isReleased = false;
            _devices = [];
            _session++;
        }
    }

    /// <summary>
    /// Gets the connected devices. The SDK only looks for devices while none is connected, so devices plugged in later are only found in the next session
    /// or after a write failed.
    /// </summary>
    /// <returns>The devices with RGB, the last known ones if the session is not connected or the devices are released.</returns>
    /// <param name="session">The session the indexes of the devices are from.</param>
    internal ImmutableArray<WootingSdkDevice> GetDevices(out int session)
    {
        lock (_lock)
        {
            session = _session;
            if (!_isConnected || _isReleased) return _devices;

            // The SDK looks for the closed devices again and gives them new indexes
            if (_areDevicesClosed)
            {
                _areDevicesClosed = false;
                session = ++_session;
            }
            if (_keyboardConnected() == 0) return _devices = [];

            byte count = _getDeviceCount();
            ImmutableArray<WootingSdkDevice>.Builder devices = ImmutableArray.CreateBuilder<WootingSdkDevice>(count);
            for (byte i = 0; i < count; i++)
            {
                // The result is not used, older SDKs return nothing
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
    /// <param name="session">The session the index is from.</param>
    /// <param name="colors">The colors as described by <see cref="COLOR_BUFFER_SIZE"/>.</param>
    /// <returns><c>true</c> if the colors were written; <c>false</c> if the write failed or the devices have to be looked for again first.</returns>
    internal bool Write(byte deviceIndex, int session, ReadOnlySpan<byte> colors)
    {
        if (colors.Length != COLOR_BUFFER_SIZE) throw new ArgumentException($"The color buffer needs {COLOR_BUFFER_SIZE} bytes.", nameof(colors));

        lock (_lock)
        {
            if (!_isConnected || _areDevicesClosed) return false;

            // A device described in an older session is looked for again, selecting its index would write another device or keep the last one selected
            if ((session == _session) && IsKnown(deviceIndex))
            {
                _selectDevice(deviceIndex);
                fixed (byte* colorsPtr = colors)
                    if ((_arraySetFull(colorsPtr) != 0) && (_arrayUpdateKeyboard() != 0))
                        return true;

                _areDevicesClosed = true;
            }
        }

        _onDevicesChanged();
        return false;
    }

    /// <summary>
    /// Restores the colors the specified device had before it was written. Devices of another session or that the SDK does not know are skipped.
    /// </summary>
    /// <param name="deviceIndex">The index of the device.</param>
    /// <param name="session">The session the index is from.</param>
    internal void Reset(byte deviceIndex, int session)
    {
        lock (_lock)
        {
            if (!_isConnected || _areDevicesClosed || (session != _session) || !IsKnown(deviceIndex)) return;

            _selectDevice(deviceIndex);
            if (_resetRgb() != 0) return;

            _areDevicesClosed = true;
        }

        _onDevicesChanged();
    }

    /// <summary>
    /// Reads the index of the profile that is active on the specified device.
    /// </summary>
    /// <param name="deviceIndex">The index of the device.</param>
    /// <param name="session">The session the index is from.</param>
    /// <param name="profile">The index of the profile, 0 is the digital profile.</param>
    /// <returns><c>true</c> if the profile was read; <c>false</c> if the SDK does not support it, the device is not connected or did not answer.</returns>
    internal bool TryGetProfile(byte deviceIndex, int session, out int profile)
    {
        profile = -1;
        if (_sendFeatureWithResponse == null) return false;

        lock (_lock)
        {
            if (!_isConnected || _areDevicesClosed || (session != _session)) return false;

            WootingSdkDevice? device = Find(deviceIndex);
            if (device == null) return false;

            _selectDevice(deviceIndex);
            fixed (byte* response = _featureResponse)
                if (_sendFeatureWithResponse(response, FEATURE_RESPONSE_SIZE, GET_CURRENT_KEYBOARD_PROFILE_INDEX, 0, 0, 0, 0) > 0)
                {
                    profile = _featureResponse[device.V2Interface ? 5 : 4];
                    return true;
                }

            // Like a failed write the SDK closes all devices
            _areDevicesClosed = true;
        }

        _onDevicesChanged();
        return false;
    }

    private bool IsKnown(byte deviceIndex) => Find(deviceIndex) != null;

    private WootingSdkDevice? Find(byte deviceIndex)
    {
        foreach (WootingSdkDevice device in _devices)
            if (device.Index == deviceIndex)
                return device;

        return null;
    }

    /// <summary>
    /// Restores the colors of all devices and closes them until <see cref="Resume"/> is called.
    /// </summary>
    /// <remarks>
    /// Closing them later would restore the colors again, even if another application wrote them in the meantime.
    /// </remarks>
    internal void Release()
    {
        lock (_lock)
        {
            if (!_isConnected) return;

            _close();

            _areDevicesClosed = true;
            _isReleased = true;
        }
    }

    /// <summary>
    /// Lets the next <see cref="GetDevices"/> look for the released devices again.
    /// </summary>
    internal void Resume()
    {
        lock (_lock)
            _isReleased = false;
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
            _areDevicesClosed = false;
            _isReleased = false;
            _devices = [];
        }
    }

    #endregion
}
