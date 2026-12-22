using System.Text;
using RGB.NET.Core;
using RGB.NET.Devices.Wooting;

namespace RGB.NET.Devices.Tests.Wooting;

/// <summary>
/// The fake of the Wooting RGB SDK. It only looks for keyboards while it has none open, an unplugged keyboard is noticed by the next write to it.
/// </summary>
internal sealed unsafe class FakeWootingRgbSdk : NativeFake
{
    #region Constants

    private const int BUFFER_SIZE = 6 * 21 * 3;

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<byte*, byte*, int, int, void> _plug;
    private readonly delegate* unmanaged[Cdecl]<byte*, void> _unplug;
    private readonly delegate* unmanaged[Cdecl]<byte*, int, int, void> _setProfile;
    private readonly delegate* unmanaged[Cdecl]<void> _clearColors;
    private readonly delegate* unmanaged[Cdecl]<byte*, byte*, int, int> _getColors;
    private readonly delegate* unmanaged[Cdecl]<byte*, void> _writeFromOutside;
    private readonly delegate* unmanaged[Cdecl]<byte*, int> _isReset;
    private readonly delegate* unmanaged[Cdecl]<int> _isOpen;

    /// <summary>
    /// Gets a value indicating whether the SDK has keyboards open.
    /// </summary>
    public bool IsOpen => _isOpen() != 0;

    #endregion

    #region Constructors

    public FakeWootingRgbSdk()
        : base("wooting-rgb-sdk")
    {
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _plug = (delegate* unmanaged[Cdecl]<byte*, byte*, int, int, void>)GetExport("Fake_Plug");
        _unplug = (delegate* unmanaged[Cdecl]<byte*, void>)GetExport("Fake_Unplug");
        _setProfile = (delegate* unmanaged[Cdecl]<byte*, int, int, void>)GetExport("Fake_SetProfile");
        _clearColors = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearColors");
        _getColors = (delegate* unmanaged[Cdecl]<byte*, byte*, int, int>)GetExport("Fake_GetColors");
        _writeFromOutside = (delegate* unmanaged[Cdecl]<byte*, void>)GetExport("Fake_WriteFromOutside");
        _isReset = (delegate* unmanaged[Cdecl]<byte*, int>)GetExport("Fake_IsReset");
        _isOpen = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_IsOpen");

        Reset();
    }

    #endregion

    #region Methods

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value + '\0');

    protected override void Reset() => _reset();

    /// <summary>
    /// Plugs a keyboard in. The SDK finds it once it has none open.
    /// </summary>
    /// <param name="id">The id the tests know the keyboard by.</param>
    public void Plug(string id, string model, WootingDeviceType deviceType, WootingLayoutType layout)
    {
        fixed (byte* idPtr = Utf8(id), modelPtr = Utf8(model))
            _plug(idPtr, modelPtr, (int)deviceType, (int)layout);
    }

    /// <summary>
    /// Unplugs the specified keyboard, the SDK notices it with the next write.
    /// </summary>
    public void Unplug(string id)
    {
        fixed (byte* idPtr = Utf8(id))
            _unplug(idPtr);
    }

    /// <summary>
    /// Sets the active profile of the specified keyboard and whether it uses the v2 interface, which the SDK reads when it finds the keyboard.
    /// </summary>
    public void SetProfile(string id, int profile, bool v2Interface)
    {
        fixed (byte* idPtr = Utf8(id))
            _setProfile(idPtr, profile, v2Interface ? 1 : 0);
    }

    /// <summary>
    /// Turns all LEDs off, like hardware that lost its colors.
    /// </summary>
    public void ClearColors() => _clearColors();

    /// <summary>
    /// Gets the colors the keys of the specified keyboard show, row by row. It is empty if the keyboard is not plugged.
    /// </summary>
    public Color[] GetColors(string id)
    {
        byte[] buffer = new byte[BUFFER_SIZE];
        int count;
        fixed (byte* idPtr = Utf8(id), bufferPtr = buffer)
            count = _getColors(idPtr, bufferPtr, buffer.Length);

        Color[] colors = new Color[count / 3];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = Color.FromRgb(buffer[i * 3], buffer[(i * 3) + 1], buffer[(i * 3) + 2]);

        return colors;
    }

    /// <summary>
    /// Lets another application write the specified keyboard, so it does not show its own colors anymore.
    /// </summary>
    public void WriteFromOutside(string id)
    {
        fixed (byte* idPtr = Utf8(id))
            _writeFromOutside(idPtr);
    }

    /// <summary>
    /// Gets a value indicating whether the specified keyboard shows its own colors again, until it is written the next time.
    /// </summary>
    public bool IsReset(string id)
    {
        fixed (byte* idPtr = Utf8(id))
            return _isReset(idPtr) != 0;
    }

    #endregion
}
