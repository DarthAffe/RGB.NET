using System;
using RGB.NET.Devices.Razer;

namespace RGB.NET.Devices.Tests.Razer;

/// <summary>
/// The fake of the Razer Chroma-SDK. The Chroma service runs, the effects are shown on the endpoints, not on devices.
/// </summary>
internal sealed unsafe class FakeRzChromaSDK : NativeFake
{
    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<void> _reset;
    private readonly delegate* unmanaged[Cdecl]<int, void> _setRunning;
    private readonly delegate* unmanaged[Cdecl]<RazerError, void> _setInitResult;
    private readonly delegate* unmanaged[Cdecl]<void> _clearShown;
    private readonly delegate* unmanaged[Cdecl]<int, uint*, int, int> _getShown;
    private readonly delegate* unmanaged[Cdecl]<int> _isInitialized;
    private readonly delegate* unmanaged[Cdecl]<int> _getEffectCount;

    /// <summary>
    /// Sets a value indicating whether the Chroma service runs. The clients and their effects end with it.
    /// </summary>
    public bool IsRunning { set => _setRunning(value ? 1 : 0); }

    /// <summary>
    /// Sets the result of the initialization. Anything but <see cref="RazerError.Success"/> lets it fail.
    /// </summary>
    public RazerError InitResult { set => _setInitResult(value); }

    /// <summary>
    /// Gets a value indicating whether the provider is initialized.
    /// </summary>
    public bool IsInitialized => _isInitialized() != 0;

    /// <summary>
    /// Gets the number of effects created and not deleted.
    /// </summary>
    public int EffectCount => _getEffectCount();

    #endregion

    #region Constructors

    public FakeRzChromaSDK()
        : base("RzChromaSDK")
    {
        _reset = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_Reset");
        _setRunning = (delegate* unmanaged[Cdecl]<int, void>)GetExport("Fake_SetRunning");
        _setInitResult = (delegate* unmanaged[Cdecl]<RazerError, void>)GetExport("Fake_SetInitResult");
        _clearShown = (delegate* unmanaged[Cdecl]<void>)GetExport("Fake_ClearShown");
        _getShown = (delegate* unmanaged[Cdecl]<int, uint*, int, int>)GetExport("Fake_GetShown");
        _isInitialized = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_IsInitialized");
        _getEffectCount = (delegate* unmanaged[Cdecl]<int>)GetExport("Fake_GetEffectCount");

        Reset();
    }

    #endregion

    #region Methods

    protected override void Reset() => _reset();

    /// <summary>
    /// Turns all LEDs off, like hardware that lost its colors.
    /// </summary>
    public void ClearShown() => _clearShown();

    /// <summary>
    /// Gets the colors shown on the specified endpoint, in the 0x00BBGGRR format of the SDK. It is empty if the endpoint never showed an effect.
    /// </summary>
    public uint[] GetShown(RazerEndpointType endpoint)
    {
        int index = endpoint switch
        {
            RazerEndpointType.Keyboard or RazerEndpointType.LaptopKeyboard => 0,
            RazerEndpointType.Mouse => 1,
            RazerEndpointType.Headset => 2,
            RazerEndpointType.Mousepad => 3,
            RazerEndpointType.Keypad => 4,
            RazerEndpointType.ChromaLink => 5,
            _ => throw new ArgumentOutOfRangeException(nameof(endpoint), endpoint, null)
        };

        uint[] colors = new uint[512];
        int count;
        fixed (uint* colorsPtr = colors)
            count = _getShown(index, colorsPtr, colors.Length);

        return colors[..count];
    }

    #endregion
}
