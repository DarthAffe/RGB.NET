#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Corsair.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// iCUE-SDK: contains device search filter
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct _CorsairDeviceFilter
{
    #region Properties & Fields

    /// <summary>
    /// iCUE-SDK: mask that describes device types, formed as logical “or” of CorsairDeviceType enum values
    /// </summary>
    // ReSharper disable once NotAccessedField.Global
    internal CorsairDeviceType deviceTypeMask;

    #endregion

    #region Constructors

    public _CorsairDeviceFilter(CorsairDeviceType filter)
    {
        this.deviceTypeMask = filter;
    }

    #endregion
}
