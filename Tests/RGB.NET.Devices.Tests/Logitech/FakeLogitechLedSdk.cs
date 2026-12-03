using RGB.NET.Devices.Logitech;

namespace RGB.NET.Devices.Tests.Logitech;

/// <summary>
/// The fake of the Logitech LED SDK. G HUB runs, the lighting is kept per key, per zone and per kind of device, in percent.
/// </summary>
internal sealed unsafe class FakeLogitechLedSdk : NativeFake
{
    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setRunning;
    private readonly delegate* unmanaged[Cdecl]<void> _clearLighting;
    private readonly delegate* unmanaged[Cdecl]<int, int*, int> _getDevice;
    private readonly delegate* unmanaged[Cdecl]<int, int*, int> _getKey;
    private readonly delegate* unmanaged[Cdecl]<int, int, int, int, int> _countZones;
    private readonly delegate* unmanaged[Cdecl]<int> _isInitialized;
    private readonly delegate* unmanaged[Cdecl]<int> _isSaved;
    private readonly delegate* unmanaged[Cdecl]<int> _isRestored;

    /// <summary>
    /// Sets a value indicating whether G HUB runs. The SDK cannot do anything while it is closed.
    /// </summary>
    public bool IsRunning { set => _setRunning(value ? 1 : 0); }

    public bool IsInitialized => _isInitialized() != 0;

    /// <summary>
    /// Gets a value indicating whether the lighting of G HUB was saved.
    /// </summary>
    public bool IsSaved => _isSaved() != 0;

    /// <summary>
    /// Gets a value indicating whether the saved lighting is shown again, until the next change.
    /// </summary>
    public bool IsRestored => _isRestored() != 0;

    #endregion

    #region Constructors

    public FakeLogitechLedSdk()
        : base("LogitechLedEnginesWrapper")
    {
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _setRunning = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetRunning");
        _clearLighting = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearLighting");
        _getDevice = (delegate* unmanaged[Cdecl]<int, int*, int>)GetExport("Fake_GetDevice");
        _getKey = (delegate* unmanaged[Cdecl]<int, int*, int>)GetExport("Fake_GetKey");
        _countZones = (delegate* unmanaged[Cdecl]<int, int, int, int, int>)GetExport("Fake_CountZones");
        _isInitialized = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_IsInitialized");
        _isSaved = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_IsSaved");
        _isRestored = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_IsRestored");

        Reset();
    }

    #endregion

    #region Methods

    protected override void Reset() => _reset();

    /// <summary>
    /// Turns all LEDs off, like hardware that lost its colors.
    /// </summary>
    public void ClearLighting() => _clearLighting();

    /// <summary>
    /// Gets the lighting set for all devices of the specified kind, <c>null</c> if none was set.
    /// </summary>
    public (int r, int g, int b)? GetDevice(LogitechDeviceCaps kind)
    {
        int* rgb = stackalloc int[3];
        return _getDevice((int)kind, rgb) != 0 ? (rgb[0], rgb[1], rgb[2]) : null;
    }

    /// <summary>
    /// Gets the lighting set for the specified key of the per-key devices, <c>null</c> if none was set.
    /// </summary>
    public (int r, int g, int b)? GetKey(LogitechLedId key)
    {
        int* rgb = stackalloc int[3];
        return _getKey((int)key, rgb) != 0 ? (rgb[0], rgb[1], rgb[2]) : null;
    }

    /// <summary>
    /// Gets the number of zones of the specified device type with the specified lighting.
    /// </summary>
    public int CountZones(LogitechDeviceType deviceType, (int r, int g, int b) lighting) => _countZones((int)deviceType, lighting.r, lighting.g, lighting.b);

    #endregion
}
