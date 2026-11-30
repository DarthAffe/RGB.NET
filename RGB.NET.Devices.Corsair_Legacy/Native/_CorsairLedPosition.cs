#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.CorsairLegacy.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// CUE-SDK: contains led id and position of led rectangle.Most of the keys are rectangular.
/// In case if key is not rectangular(like Enter in ISO / UK layout) it returns the smallest rectangle that fully contains the key
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct _CorsairLedPosition
{
    #region Properties & Fields

    /// <summary>
    /// CUE-SDK: identifier of led
    /// </summary>
    internal CorsairLedId ledId;

    /// <summary>
    /// CUE-SDK: values in mm
    /// </summary>
    internal double top;

    /// <summary>
    /// CUE-SDK: values in mm
    /// </summary>
    internal double left;

    /// <summary>
    /// CUE-SDK: values in mm
    /// </summary>
    internal double height;

    /// <summary>
    /// CUE-SDK: values in mm
    /// </summary>
    internal double width;

    #endregion
}
