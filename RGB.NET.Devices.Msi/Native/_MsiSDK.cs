#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Msi.Exceptions;

namespace RGB.NET.Devices.Msi.Native;

/// <summary>
/// Represents the functions of a loaded Mystic Light SDK.
/// </summary>
/// <remarks>
/// The SDK uses BSTRs and SAFEARRAYs of BSTRs. Every BSTR and array returned by the SDK is owned by the caller.
/// </remarks>
internal sealed unsafe partial class _MsiSDK
{
    #region Constants

    internal const int MLAPI_OK = 0;
    internal const int MLAPI_ERROR = -1;
    internal const int MLAPI_TIMEOUT = -2;
    internal const int MLAPI_NO_IMPLEMENTED = -3;
    internal const int MLAPI_NOT_INITIALIZED = -4;
    internal const int MLAPI_INVALID_ARGUMENT = -101;
    internal const int MLAPI_DEVICE_NOT_FOUND = -102;
    internal const int MLAPI_NOT_SUPPORTED = -103;

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<int> _initialize;
    private readonly delegate* unmanaged[Cdecl]<_SafeArray**, _SafeArray**, int> _getDeviceInfo;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int, int, int, int> _setLedColor;
    private readonly delegate* unmanaged[Cdecl]<nint, int, nint, int> _setLedStyle;
    private readonly delegate* unmanaged[Cdecl]<int, nint*, int> _getErrorMessage;

    /// <summary>
    /// Gets the library the functions are loaded from.
    /// </summary>
    internal NativeLibraryHandle Library { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="_MsiSDK"/> class.
    /// </summary>
    /// <param name="library">The loaded SDK.</param>
    /// <exception cref="EntryPointNotFoundException">A function is missing in the library.</exception>
    internal _MsiSDK(NativeLibraryHandle library)
    {
        this.Library = library;

        _initialize = (delegate* unmanaged[Cdecl]<int>)library.GetExport("MLAPI_Initialize");
        _getDeviceInfo = (delegate* unmanaged[Cdecl]<_SafeArray**, _SafeArray**, int>)library.GetExport("MLAPI_GetDeviceInfo");
        _setLedColor = (delegate* unmanaged[Cdecl]<nint, int, int, int, int, int>)library.GetExport("MLAPI_SetLedColor");
        _setLedStyle = (delegate* unmanaged[Cdecl]<nint, int, nint, int>)library.GetExport("MLAPI_SetLedStyle");
        _getErrorMessage = (delegate* unmanaged[Cdecl]<int, nint*, int>)library.GetExport("MLAPI_GetErrorMessage");
    }

    #endregion

    #region Methods

    /// <summary>
    /// MLAPI: initializes the SDK.
    /// </summary>
    internal int Initialize() => _initialize();

    /// <summary>
    /// MLAPI: gets the types of the devices and the number of their LEDs.
    /// </summary>
    internal int GetDeviceInfo(out ImmutableArray<MsiSdkDevice> devices)
    {
        _SafeArray* types = null;
        _SafeArray* ledCounts = null;
        try
        {
            int result = _getDeviceInfo(&types, &ledCounts);
            devices = result == MLAPI_OK ? MsiSdkDevice.From(_SafeArray.ReadStrings(types), _SafeArray.ReadStrings(ledCounts)) : [];
            return result;
        }
        finally
        {
            if (types != null) _ = SafeArrayDestroy(types);
            if (ledCounts != null) _ = SafeArrayDestroy(ledCounts);
        }
    }

    /// <summary>
    /// MLAPI: sets the color of a LED.
    /// </summary>
    /// <param name="type">The device type as BSTR.</param>
    /// <param name="index">The index of the LED.</param>
    /// <param name="r">The red value.</param>
    /// <param name="g">The green value.</param>
    /// <param name="b">The blue value.</param>
    internal int SetLedColor(nint type, int index, int r, int g, int b) => _setLedColor(type, index, r, g, b);

    /// <summary>
    /// MLAPI: sets the style of a LED.
    /// </summary>
    internal int SetLedStyle(string type, int index, string style)
    {
        nint typeBstr = Marshal.StringToBSTR(type);
        nint styleBstr = Marshal.StringToBSTR(style);
        try
        {
            return _setLedStyle(typeBstr, index, styleBstr);
        }
        finally
        {
            Marshal.FreeBSTR(styleBstr);
            Marshal.FreeBSTR(typeBstr);
        }
    }

    /// <summary>
    /// MLAPI: gets the description of an error code.
    /// </summary>
    /// <returns>The description, "Unknown error" if the SDK has none.</returns>
    internal string GetErrorMessage(int errorCode)
    {
        nint description = 0;
        try
        {
            return (_getErrorMessage(errorCode, &description) == MLAPI_OK) && (description != 0) ? Marshal.PtrToStringBSTR(description) : "Unknown error";
        }
        finally
        {
            if (description != 0)
                Marshal.FreeBSTR(description);
        }
    }

    /// <summary>
    /// Creates the exception for a failed call.
    /// </summary>
    /// <param name="errorCode">The error code returned by the SDK.</param>
    /// <param name="message">The message which describes what failed.</param>
    /// <returns>The exception.</returns>
    internal MysticLightException CreateException(int errorCode, string message) => new(errorCode, GetErrorMessage(errorCode), message);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayDestroy(_SafeArray* array);

    #endregion
}
