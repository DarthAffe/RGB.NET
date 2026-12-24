using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using RGB.NET.Core;
using RGB.NET.Devices.Corsair;

namespace RGB.NET.Devices.Tests.Corsair;

/// <summary>
/// The fake of the iCUE-SDK. iCUE is connected as soon as the provider connects, its callbacks come from its own thread.
/// </summary>
internal sealed unsafe class FakeICUESDK : NativeFake
{
    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<int, byte*, byte*, byte*, uint, int, void> _addDevice;
    private readonly delegate* unmanaged[Cdecl]<byte*, int, int, int*, int*, void> _setChannel;
    private readonly delegate* unmanaged[Cdecl]<byte*, void> _removeDevice;
    private readonly delegate* unmanaged[Cdecl]<void> _loseSession;
    private readonly delegate* unmanaged[Cdecl]<byte*, void> _takeControl;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setRefusesControl;
    private readonly delegate* unmanaged[Cdecl]<void> _clearColors;
    private readonly delegate* unmanaged[Cdecl]<byte*, LedColor*, int, int> _getColors;
    private readonly delegate* unmanaged[Cdecl]<int> _isConnected;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _isControlled;
    private readonly delegate* unmanaged[Cdecl]<int> _getControlRequests;
    private readonly delegate* unmanaged[Cdecl]<int> _getOpenProperties;

    /// <summary>
    /// Gets a value indicating whether a session is connected.
    /// </summary>
    public bool IsConnected => _isConnected() != 0;

    /// <summary>
    /// Gets the number of times the control over a device was requested.
    /// </summary>
    public int ControlRequests => _getControlRequests();

    /// <summary>
    /// Sets a value indicating whether every request for the control over a device is refused.
    /// </summary>
    public bool RefusesControl { set => _setRefusesControl(value ? 1 : 0); }

    /// <summary>
    /// Gets the number of properties the SDK handed out that are not freed.
    /// </summary>
    public int OpenProperties => _getOpenProperties();

    #endregion

    #region Constructors

    public FakeICUESDK()
        : base("iCUESDK")
    {
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _addDevice = (delegate* unmanaged[Cdecl]<int, byte*, byte*, byte*, uint, int, void>)GetExport("Fake_AddDevice");
        _setChannel = (delegate* unmanaged[Cdecl]<byte*, int, int, int*, int*, void>)GetExport("Fake_SetChannel");
        _removeDevice = (delegate* unmanaged[Cdecl]<byte*, void>)GetExport("Fake_RemoveDevice");
        _loseSession = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_LoseSession");
        _takeControl = (delegate* unmanaged[Cdecl]<byte*, void>)GetExport("Fake_TakeControl");
        _setRefusesControl = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetRefusesControl");
        _clearColors = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearColors");
        _getColors = (delegate* unmanaged[Cdecl]<byte*, LedColor*, int, int>)GetExport("Fake_GetColors");
        _isConnected = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_IsConnected");
        _isControlled = (delegate* unmanaged[Cdecl]<byte*, int>)GetExport("Fake_IsControlled");
        _getControlRequests = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetControlRequests");
        _getOpenProperties = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetOpenProperties");

        Reset();
    }

    #endregion

    #region Methods

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value + '\0');

    protected override void Reset() => _reset();

    /// <summary>
    /// Plugs a device in. Its LEDs are numbered from 1 in the specified group.
    /// </summary>
    public void AddDevice(CorsairDeviceType type, string deviceId, string serial, string model, CorsairLedGroup ledGroup, int ledCount)
    {
        fixed (byte* id = Utf8(deviceId), serialPtr = Utf8(serial), modelPtr = Utf8(model))
            _addDevice((int)type, id, serialPtr, modelPtr, (uint)ledGroup, ledCount);
    }

    /// <summary>
    /// Sets the devices connected to a channel of the specified device.
    /// </summary>
    public void SetChannel(string deviceId, int channel, params (CorsairChannelDeviceType type, int ledCount)[] devices)
    {
        int[] types = [.. devices.Select(x => (int)x.type)];
        int[] ledCounts = [.. devices.Select(x => x.ledCount)];

        fixed (byte* id = Utf8(deviceId))
        fixed (int* typesPtr = types, ledCountsPtr = ledCounts)
            _setChannel(id, channel, devices.Length, typesPtr, ledCountsPtr);
    }

    public void RemoveDevice(string deviceId)
    {
        fixed (byte* id = Utf8(deviceId))
            _removeDevice(id);
    }

    /// <summary>
    /// Ends the session like a closed iCUE.
    /// </summary>
    public void LoseSession() => _loseSession();

    /// <summary>
    /// Lets another client take the exclusive control over the specified device.
    /// </summary>
    public void TakeControl(string deviceId)
    {
        fixed (byte* id = Utf8(deviceId))
            _takeControl(id);
    }

    /// <summary>
    /// Turns all LEDs off, like hardware that lost its colors.
    /// </summary>
    public void ClearColors() => _clearColors();

    /// <summary>
    /// Gets the colors the LEDs of the specified device show.
    /// </summary>
    public Color[] GetColors(string deviceId)
    {
        LedColor[] colors = new LedColor[512];
        int count;
        fixed (byte* id = Utf8(deviceId))
        fixed (LedColor* colorsPtr = colors)
            count = _getColors(id, colorsPtr, colors.Length);

        return [.. colors.Take(count).Select(x => Color.FromRgb(x.R, x.G, x.B))];
    }

    /// <summary>
    /// Gets a value indicating whether the provider requested the control over the specified device and did not release it.
    /// </summary>
    public bool IsControlled(string deviceId)
    {
        fixed (byte* id = Utf8(deviceId))
            return _isControlled(id) != 0;
    }

    #endregion

    // CorsairLedColor of the header, independent of the struct of the provider
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct LedColor
    {
        public readonly uint Id;
        public readonly byte R;
        public readonly byte G;
        public readonly byte B;
        public readonly byte A;
    }
}
