using RGB.NET.Core;
using RGB.NET.Devices.CoolerMaster;

namespace RGB.NET.Devices.Tests.CoolerMaster;

/// <summary>
/// The fake of the Cooler Master SDK. The devices are known by their index, a device only shows the colors written while it is controlled.
/// </summary>
internal sealed unsafe class FakeCMSDK : NativeFake
{
    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setVersion;
    private readonly delegate* unmanaged[Cdecl]<int, int, void> _plug;
    private readonly delegate* unmanaged[Cdecl]<int, void> _unplug;
    private readonly delegate* unmanaged[Cdecl]<void> _clearColors;
    private readonly delegate* unmanaged[Cdecl]<int, int, int, int, int> _countColor;
    private readonly delegate* unmanaged[Cdecl]<int, int> _isControlled;
    private readonly delegate* unmanaged[Cdecl]<int> _getUncontrolledWrites;

    /// <summary>
    /// Sets the version the SDK reports.
    /// </summary>
    public int Version { set => _setVersion(value); }

    /// <summary>
    /// Gets the number of writes to devices that were not controlled.
    /// </summary>
    public int UncontrolledWrites => _getUncontrolledWrites();

    #endregion

    #region Constructors

    public FakeCMSDK()
        : base("CMSDK")
    {
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _setVersion = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetVersion");
        _plug = (delegate* unmanaged[Cdecl]<int, int, void>)GetExport("Fake_Plug");
        _unplug = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_Unplug");
        _clearColors = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearColors");
        _countColor = (delegate* unmanaged[Cdecl]<int, int, int, int, int>)GetExport("Fake_CountColor");
        _isControlled = (delegate* unmanaged[Cdecl]<int, int>)GetExport("Fake_IsControlled");
        _getUncontrolledWrites = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetUncontrolledWrites");

        Reset();
    }

    #endregion

    #region Methods

    protected override void Reset() => _reset();

    /// <summary>
    /// Plugs a device in with the specified physical layout. A plugged device only gets the layout.
    /// </summary>
    public void Plug(CoolerMasterDevicesIndexes device, CoolerMasterPhysicalKeyboardLayout layout = CoolerMasterPhysicalKeyboardLayout.UNINIT)
        => _plug((int)device, (int)layout);

    /// <summary>
    /// Unplugs the device, it loses its colors and the control.
    /// </summary>
    public void Unplug(CoolerMasterDevicesIndexes device) => _unplug((int)device);

    /// <summary>
    /// Turns all LEDs off, like hardware that lost its colors.
    /// </summary>
    public void ClearColors() => _clearColors();

    /// <summary>
    /// Gets the number of LEDs of the specified device showing the specified color.
    /// </summary>
    public int CountColor(CoolerMasterDevicesIndexes device, Color color) => _countColor((int)device, color.R8, color.G8, color.B8);

    public bool IsControlled(CoolerMasterDevicesIndexes device) => _isControlled((int)device) != 0;

    #endregion
}
