using RGB.NET.Core;

namespace RGB.NET.Devices.Tests.Msi;

/// <summary>
/// The fake of the MSI Mystic Light SDK. MSI Center runs, the devices are known by their type.
/// </summary>
internal sealed unsafe class FakeMysticLightSdk : NativeFake
{
    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<char*, int, void> _addDevice;
    private readonly delegate* unmanaged[Cdecl]<char*, void> _removeDevice;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setRunning;
    private readonly delegate* unmanaged[Cdecl]<void> _clearColors;
    private readonly delegate* unmanaged[Cdecl]<char*, int*, int, int> _getColors;
    private readonly delegate* unmanaged[Cdecl]<char*, char*, int> _countStyle;
    private readonly delegate* unmanaged[Cdecl]<char*, int> _getStyleChanges;

    /// <summary>
    /// Sets a value indicating whether MSI Center runs. A started one needs the SDK to be initialized again.
    /// </summary>
    public bool IsRunning { set => _setRunning(value ? 1 : 0); }

    #endregion

    #region Constructors

    public FakeMysticLightSdk()
        : base("MysticLight_SDK")
    {
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _addDevice = (delegate* unmanaged[Cdecl]<char*, int, void>)GetExport("Fake_AddDevice");
        _removeDevice = (delegate* unmanaged[Cdecl]<char*, void>)GetExport("Fake_RemoveDevice");
        _setRunning = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetRunning");
        _clearColors = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearColors");
        _getColors = (delegate* unmanaged[Cdecl]<char*, int*, int, int>)GetExport("Fake_GetColors");
        _countStyle = (delegate* unmanaged[Cdecl]<char*, char*, int>)GetExport("Fake_CountStyle");
        _getStyleChanges = (delegate* unmanaged[Cdecl]<char*, int>)GetExport("Fake_GetStyleChanges");

        Reset();
    }

    #endregion

    #region Methods

    protected override void Reset() => _reset();

    public void AddDevice(string type, int ledCount)
    {
        fixed (char* typePtr = type)
            _addDevice(typePtr, ledCount);
    }

    public void RemoveDevice(string type)
    {
        fixed (char* typePtr = type)
            _removeDevice(typePtr);
    }

    /// <summary>
    /// Turns all LEDs off, like hardware that lost its colors.
    /// </summary>
    public void ClearColors() => _clearColors();

    /// <summary>
    /// Gets the colors the LEDs of the specified device show.
    /// </summary>
    public Color[] GetColors(string type)
    {
        int[] rgb = new int[3 * 256];
        int count;
        fixed (char* typePtr = type)
        fixed (int* rgbPtr = rgb)
            count = _getColors(typePtr, rgbPtr, rgb.Length / 3);

        Color[] colors = new Color[count];
        for (int i = 0; i < count; i++)
            colors[i] = Color.FromRgb((byte)rgb[i * 3], (byte)rgb[(i * 3) + 1], (byte)rgb[(i * 3) + 2]);

        return colors;
    }

    /// <summary>
    /// Gets the number of LEDs of the specified device using the specified style.
    /// </summary>
    public int CountStyle(string type, string style)
    {
        fixed (char* typePtr = type, stylePtr = style)
            return _countStyle(typePtr, stylePtr);
    }

    /// <summary>
    /// Gets the number of times the style of a LED of the specified device was set.
    /// </summary>
    public int GetStyleChanges(string type)
    {
        fixed (char* typePtr = type)
            return _getStyleChanges(typePtr);
    }

    #endregion
}
