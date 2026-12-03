using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using RGB.NET.Core;
using RGB.NET.Devices.CorsairLegacy;

namespace RGB.NET.Devices.Tests.CorsairLegacy;

/// <summary>
/// The fake of the CUE SDK 3. CUE runs and knows the devices by their index, it does not tell about changes.
/// </summary>
internal sealed unsafe class FakeCUESDK : NativeFake
{
    #region Constants

    public const string SERVER_VERSION = "3.38.61";

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<int, byte*, byte*, int, int, void> _addDevice;
    private readonly delegate* unmanaged[Cdecl]<byte*, int, int, int*, int*, void> _setChannel;
    private readonly delegate* unmanaged[Cdecl]<byte*, void> _removeDevice;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setRunning;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setBreakingChanges;
    private readonly delegate* unmanaged[Cdecl]<int, int, void> _failFlushes;
    private readonly delegate* unmanaged[Cdecl]<int> _getFailingFlushes;
    private readonly delegate* unmanaged[Cdecl]<void> _clearColors;
    private readonly delegate* unmanaged[Cdecl]<byte*, LedColor*, int, int> _getColors;
    private readonly delegate* unmanaged[Cdecl]<int> _getLayerPriority;

    /// <summary>
    /// Sets a value indicating whether CUE runs. A started CUE needs a new handshake.
    /// </summary>
    public bool IsRunning { set => _setRunning(value ? 1 : 0); }

    /// <summary>
    /// Sets a value indicating whether the handshake reports a CUE the SDK is not compatible with.
    /// </summary>
    public bool BreakingChanges { set => _setBreakingChanges(value ? 1 : 0); }

    /// <summary>
    /// Gets the layer priority set by the provider, -1 if it never set one.
    /// </summary>
    public int LayerPriority => _getLayerPriority();

    /// <summary>
    /// Gets the number of flushes still failing.
    /// </summary>
    public int FailingFlushes => _getFailingFlushes();

    #endregion

    #region Constructors

    public FakeCUESDK()
        : base("CUESDK")
    {
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _addDevice = (delegate* unmanaged[Cdecl]<int, byte*, byte*, int, int, void>)GetExport("Fake_AddDevice");
        _setChannel = (delegate* unmanaged[Cdecl]<byte*, int, int, int*, int*, void>)GetExport("Fake_SetChannel");
        _removeDevice = (delegate* unmanaged[Cdecl]<byte*, void>)GetExport("Fake_RemoveDevice");
        _setRunning = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetRunning");
        _setBreakingChanges = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetBreakingChanges");
        _failFlushes = (delegate* unmanaged[Cdecl]<int, int, void>)GetExport("Fake_FailFlushes");
        _getFailingFlushes = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetFailingFlushes");
        _clearColors = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearColors");
        _getColors = (delegate* unmanaged[Cdecl]<byte*, LedColor*, int, int>)GetExport("Fake_GetColors");
        _getLayerPriority = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetLayerPriority");

        Reset();
    }

    #endregion

    #region Methods

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value + '\0');

    protected override void Reset() => _reset();

    /// <summary>
    /// Plugs a device in. Its LEDs follow the specified one.
    /// </summary>
    public void AddDevice(CorsairDeviceType type, string deviceId, string model, CorsairLedId firstLed, int ledCount)
    {
        fixed (byte* id = Utf8(deviceId), modelPtr = Utf8(model))
            _addDevice((int)type, id, modelPtr, (int)firstLed, ledCount);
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

    /// <summary>
    /// Unplugs the specified device, the ones after it move up.
    /// </summary>
    public void RemoveDevice(string deviceId)
    {
        fixed (byte* id = Utf8(deviceId))
            _removeDevice(id);
    }

    /// <summary>
    /// Lets the next flushes fail with the specified error, their colors are lost.
    /// </summary>
    public void FailFlushes(int count, CorsairError error) => _failFlushes(count, (int)error);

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

        return [.. colors.Take(count).Select(x => Color.FromRgb((byte)x.R, (byte)x.G, (byte)x.B))];
    }

    #endregion

    // CorsairLedColor of the header, independent of the struct of the provider
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct LedColor
    {
        public readonly int Id;
        public readonly int R;
        public readonly int G;
        public readonly int B;
    }
}
