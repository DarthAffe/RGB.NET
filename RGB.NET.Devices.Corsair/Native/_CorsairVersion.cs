#pragma warning disable 649 // Field 'x' is never assigned
#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable NotAccessedField.Global

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Corsair.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// iCUE-SDK: contains information about version that consists of three components
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct _CorsairVersion
{
    #region Properties & Fields

    internal int major;
    internal int minor;
    internal int patch;

    #endregion

    #region Methods

    /// <inheritdoc />
    public override readonly string ToString() => $"{major}.{minor}.{patch}";

    #endregion
}
