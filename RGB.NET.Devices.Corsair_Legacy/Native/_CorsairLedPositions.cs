#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.CorsairLegacy.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// CUE-SDK: contains number of leds and arrays with their positions
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct _CorsairLedPositions
{
    #region Properties & Fields

    /// <summary>
    /// CUE-SDK: integer value.Number of elements in following array
    /// </summary>
    internal int numberOfLed;

    /// <summary>
    /// CUE-SDK: array of led positions
    /// </summary>
    internal _CorsairLedPosition* pLedPosition;

    #endregion
}
