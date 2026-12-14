// ReSharper disable NotAccessedField.Global

namespace RGB.NET.Devices.CoolerMaster.Native;

// ReSharper disable once InconsistentNaming
internal readonly struct _CoolerMasterKeyColor
{
    #region Properties & Fields

    public readonly byte R;
    public readonly byte G;
    public readonly byte B;

    #endregion

    #region Constructors

    internal _CoolerMasterKeyColor(byte r, byte g, byte b)
    {
        this.R = r;
        this.G = g;
        this.B = b;
    }

    #endregion
}
