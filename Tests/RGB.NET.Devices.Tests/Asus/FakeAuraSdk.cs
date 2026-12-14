using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Asus;

namespace RGB.NET.Devices.Tests.Asus;

/// <summary>
/// The fake of the Aura-SDK. Its AuraSdk class is registered for the multithreaded apartment of the process while the fake is used, so the provider creates it like the real one.
/// The Aura service runs, the lights show their colors after an apply while the SDK has the control.
/// </summary>
internal sealed unsafe class FakeAuraSdk : NativeFake
{
    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<int> _register;
    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<uint, char*, int, ushort*, int, void> _addDevice;
    private readonly delegate* unmanaged[Cdecl]<char*, void> _removeDevice;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setRunning;
    private readonly delegate* unmanaged[Cdecl]<void> _clearColors;
    private readonly delegate* unmanaged[Cdecl]<char*, uint, int> _countShown;
    private readonly delegate* unmanaged[Cdecl]<int> _isControlled;
    private readonly delegate* unmanaged[Cdecl]<int> _getUncontrolledApplies;
    private readonly delegate* unmanaged[Cdecl]<int> _getForeignApartmentCalls;

    /// <summary>
    /// Sets a value indicating whether the Aura service runs. The objects of a stopped service stay disconnected.
    /// </summary>
    public bool IsRunning { set => _setRunning(value ? 1 : 0); }

    /// <summary>
    /// Gets a value indicating whether the SDK has the control over the lights.
    /// </summary>
    public bool IsControlled => _isControlled() != 0;

    /// <summary>
    /// Gets the number of applies while the SDK did not have the control.
    /// </summary>
    public int UncontrolledApplies => _getUncontrolledApplies();

    /// <summary>
    /// Gets the number of calls from outside the multithreaded apartment.
    /// </summary>
    public int ForeignApartmentCalls => _getForeignApartmentCalls();

    #endregion

    #region Constructors

    public FakeAuraSdk()
        : base("AuraSdk")
    {
        _register = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_Register");
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _addDevice = (delegate* unmanaged[Cdecl]<uint, char*, int, ushort*, int, void>)GetExport("Fake_AddDevice");
        _removeDevice = (delegate* unmanaged[Cdecl]<char*, void>)GetExport("Fake_RemoveDevice");
        _setRunning = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetRunning");
        _clearColors = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearColors");
        _countShown = (delegate* unmanaged[Cdecl]<char*, uint, int>)GetExport("Fake_CountShown");
        _isControlled = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_IsControlled");
        _getUncontrolledApplies = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetUncontrolledApplies");
        _getForeignApartmentCalls = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetForeignApartmentCalls");

        Reset();

        int result = _register();
        if (result < 0) Assert.Inconclusive($"The fake of the Aura-SDK could not be registered (0x{result:X8}).");
    }

    #endregion

    #region Methods

    protected override void Reset() => _reset();

    /// <summary>
    /// Plugs a device in. Keyboards get the specified keys next to their lights.
    /// </summary>
    public void AddDevice(AsusDeviceType type, string name, int lightCount, params ushort[] keyCodes)
    {
        fixed (char* namePtr = name)
        fixed (ushort* keyCodesPtr = keyCodes)
            _addDevice((uint)type, namePtr, lightCount, keyCodesPtr, keyCodes.Length);
    }

    public void RemoveDevice(string name)
    {
        fixed (char* namePtr = name)
            _removeDevice(namePtr);
    }

    /// <summary>
    /// Turns all LEDs off, like hardware that lost its colors.
    /// </summary>
    public void ClearColors() => _clearColors();

    /// <summary>
    /// Gets the number of lights and keys of the specified device showing the specified color.
    /// </summary>
    public int CountShown(string name, Color color)
    {
        uint value = color.R8 | ((uint)color.G8 << 8) | ((uint)color.B8 << 16);
        fixed (char* namePtr = name)
            return _countShown(namePtr, value);
    }

    #endregion
}
