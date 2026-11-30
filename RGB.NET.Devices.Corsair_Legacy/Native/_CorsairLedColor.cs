#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable NotAccessedField.Global

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.CorsairLegacy.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// CUE-SDK: contains information about led and its color
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct _CorsairLedColor
{
    #region Properties & Fields

    /// <summary>
    /// CUE-SDK: identifier of LED to set
    /// </summary>
    internal CorsairLedId ledId;

    /// <summary>
    /// CUE-SDK: red   brightness[0..255]
    /// </summary>
    internal int r;

    /// <summary>
    /// CUE-SDK: green brightness[0..255]
    /// </summary>
    internal int g;

    /// <summary>
    /// CUE-SDK: blue  brightness[0..255]
    /// </summary>
    internal int b;

    #endregion

    #region Constructors

    public _CorsairLedColor(CorsairLedId ledId, int r, int g, int b)
    {
        this.ledId = ledId;
        this.r = r;
        this.g = g;
        this.b = b;
    }

    #endregion
}
