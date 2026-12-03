#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Corsair.Native;

/// <summary>
/// Represents the functions of a loaded iCUE SDK.
/// </summary>
internal sealed unsafe class _CUESDK
{
    #region Constants

    /// <summary>
    /// iCUE-SDK: medium string length
    /// </summary>
    internal const int CORSAIR_STRING_SIZE_M = 128;

    /// <summary>
    /// iCUE-SDK: maximum number of devices to be discovered
    /// </summary>
    internal const int CORSAIR_DEVICE_COUNT_MAX = 64;

    /// <summary>
    /// iCUE-SDK: maximum number of LEDs controlled by device
    /// </summary>
    internal const int CORSAIR_DEVICE_LEDCOUNT_MAX = 512;

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<void*, _CorsairSessionStateChanged*, void>, void*, CorsairError> _connect;
    private readonly delegate* unmanaged[Cdecl]<_CorsairSessionDetails*, CorsairError> _getSessionDetails;
    private readonly delegate* unmanaged[Cdecl]<CorsairError> _disconnect;
    private readonly delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<void*, _CorsairEvent*, void>, void*, CorsairError> _subscribeForEvents;
    private readonly delegate* unmanaged[Cdecl]<CorsairError> _unsubscribeFromEvents;
    private readonly delegate* unmanaged[Cdecl]<_CorsairDeviceFilter*, int, _CorsairDeviceInfo*, int*, CorsairError> _getDevices;
    private readonly delegate* unmanaged[Cdecl]<_CorsairString*, int, _CorsairLedPosition*, int*, CorsairError> _getLedPositions;
    private readonly delegate* unmanaged[Cdecl]<_CorsairString*, int, _CorsairLedColor*, CorsairError> _setLedColors;
    private readonly delegate* unmanaged[Cdecl]<_CorsairString*, CorsairAccessLevel, CorsairError> _requestControl;
    private readonly delegate* unmanaged[Cdecl]<_CorsairString*, CorsairError> _releaseControl;
    private readonly delegate* unmanaged[Cdecl]<_CorsairString*, CorsairDevicePropertyId, uint, _CorsairProperty*, CorsairError> _readDeviceProperty;
    private readonly delegate* unmanaged[Cdecl]<_CorsairProperty*, CorsairError> _freeProperty;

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

        _connect = (delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<void*, _CorsairSessionStateChanged*, void>, void*, CorsairError>)library.GetExport("CorsairConnect");
        _getSessionDetails = (delegate* unmanaged[Cdecl]<_CorsairSessionDetails*, CorsairError>)library.GetExport("CorsairGetSessionDetails");
        _disconnect = (delegate* unmanaged[Cdecl]<CorsairError>)library.GetExport("CorsairDisconnect");
        _subscribeForEvents = (delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<void*, _CorsairEvent*, void>, void*, CorsairError>)library.GetExport("CorsairSubscribeForEvents");
        _unsubscribeFromEvents = (delegate* unmanaged[Cdecl]<CorsairError>)library.GetExport("CorsairUnsubscribeFromEvents");
        _getDevices = (delegate* unmanaged[Cdecl]<_CorsairDeviceFilter*, int, _CorsairDeviceInfo*, int*, CorsairError>)library.GetExport("CorsairGetDevices");
        _getLedPositions = (delegate* unmanaged[Cdecl]<_CorsairString*, int, _CorsairLedPosition*, int*, CorsairError>)library.GetExport("CorsairGetLedPositions");
        _setLedColors = (delegate* unmanaged[Cdecl]<_CorsairString*, int, _CorsairLedColor*, CorsairError>)library.GetExport("CorsairSetLedColors");
        _requestControl = (delegate* unmanaged[Cdecl]<_CorsairString*, CorsairAccessLevel, CorsairError>)library.GetExport("CorsairRequestControl");
        _releaseControl = (delegate* unmanaged[Cdecl]<_CorsairString*, CorsairError>)library.GetExport("CorsairReleaseControl");
        _readDeviceProperty = (delegate* unmanaged[Cdecl]<_CorsairString*, CorsairDevicePropertyId, uint, _CorsairProperty*, CorsairError>)library.GetExport("CorsairReadDeviceProperty");
        _freeProperty = (delegate* unmanaged[Cdecl]<_CorsairProperty*, CorsairError>)library.GetExport("CorsairFreeProperty");
    }

    #endregion

    #region Methods

    internal CorsairError Connect(delegate* unmanaged[Cdecl]<void*, _CorsairSessionStateChanged*, void> onStateChanged) => _connect(onStateChanged, null);

    internal CorsairError GetSessionDetails(out _CorsairSessionDetails details)
    {
        details = default;
        fixed (_CorsairSessionDetails* detailsPtr = &details)
            return _getSessionDetails(detailsPtr);
    }

    internal CorsairError Disconnect() => _disconnect();

    internal CorsairError SubscribeForEvents(delegate* unmanaged[Cdecl]<void*, _CorsairEvent*, void> onEvent) => _subscribeForEvents(onEvent, null);

    internal CorsairError UnsubscribeFromEvents() => _unsubscribeFromEvents();

    internal CorsairError GetDevices(CorsairDeviceType deviceTypes, Span<_CorsairDeviceInfo> devices, out int count)
    {
        _CorsairDeviceFilter filter = new(deviceTypes);
        int size = 0;

        CorsairError error;
        fixed (_CorsairDeviceInfo* devicesPtr = devices)
            error = _getDevices(&filter, devices.Length, devicesPtr, &size);

        count = Math.Clamp(size, 0, devices.Length);
        return error;
    }

    internal CorsairError GetLedPositions(in _CorsairString deviceId, Span<_CorsairLedPosition> positions, out int count)
    {
        int size = 0;

        CorsairError error;
        fixed (_CorsairString* deviceIdPtr = &deviceId)
        fixed (_CorsairLedPosition* positionsPtr = positions)
            error = _getLedPositions(deviceIdPtr, positions.Length, positionsPtr, &size);

        count = Math.Clamp(size, 0, positions.Length);
        return error;
    }

    internal CorsairError SetLedColors(_CorsairString* deviceId, int count, _CorsairLedColor* colors) => _setLedColors(deviceId, count, colors);

    internal CorsairError RequestControl(in _CorsairString deviceId, CorsairAccessLevel accessLevel)
    {
        fixed (_CorsairString* deviceIdPtr = &deviceId)
            return _requestControl(deviceIdPtr, accessLevel);
    }

    internal CorsairError ReleaseControl(in _CorsairString deviceId)
    {
        fixed (_CorsairString* deviceIdPtr = &deviceId)
            return _releaseControl(deviceIdPtr);
    }

    /// <summary>
    /// Reads an integer property of the specified device.
    /// </summary>
    /// <param name="deviceId">The id of the device.</param>
    /// <param name="propertyId">The property to read.</param>
    /// <param name="index">The index of indexed properties, like the channel.</param>
    /// <returns>The value of the property.</returns>
    /// <exception cref="CUEException">The property could not be read or is not an integer.</exception>
    internal int ReadInt32(in _CorsairString deviceId, CorsairDevicePropertyId propertyId, uint index = 0)
    {
        _CorsairProperty property = ReadProperty(deviceId, propertyId, index);
        try
        {
            ThrowIfWrongType(property, CorsairDataType.Int32, propertyId);
            return property.value.int32;
        }
        finally
        {
            _freeProperty(&property);
        }
    }

    /// <summary>
    /// Reads an integer array property of the specified device.
    /// </summary>
    /// <param name="deviceId">The id of the device.</param>
    /// <param name="propertyId">The property to read.</param>
    /// <param name="index">The index of indexed properties, like the channel.</param>
    /// <returns>The values of the property.</returns>
    /// <exception cref="CUEException">The property could not be read or is not an integer array.</exception>
    internal int[] ReadInt32Array(in _CorsairString deviceId, CorsairDevicePropertyId propertyId, uint index = 0)
    {
        _CorsairProperty property = ReadProperty(deviceId, propertyId, index);
        try
        {
            ThrowIfWrongType(property, CorsairDataType.Int32Array, propertyId);

            _CorsairDataValue.CorsairDataTypeArray array = property.value.array;
            return array.count == 0 ? [] : new ReadOnlySpan<int>(array.items, checked((int)array.count)).ToArray();
        }
        finally
        {
            // The array is owned by the SDK
            _freeProperty(&property);
        }
    }

    private _CorsairProperty ReadProperty(in _CorsairString deviceId, CorsairDevicePropertyId propertyId, uint index)
    {
        _CorsairProperty property = default;

        CorsairError error;
        fixed (_CorsairString* deviceIdPtr = &deviceId)
            error = _readDeviceProperty(deviceIdPtr, propertyId, index, &property);

        if (error != CorsairError.Success) throw new CUEException(error, $"Failed to read the property '{propertyId}' ({index}) of the iCUE device '{deviceId}'.");
        return property;
    }

    private static void ThrowIfWrongType(in _CorsairProperty property, CorsairDataType expected, CorsairDevicePropertyId propertyId)
    {
        if (property.type != expected)
            throw new CUEException(CorsairError.InvalidOperation, $"Failed to read the property '{propertyId}', it is a '{property.type}' instead of a '{expected}'.");
    }

    #endregion
}
