#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Razer.Native;

/// <summary>
/// Represents the functions of a loaded Razer Chroma SDK.
/// </summary>
internal sealed unsafe class _RazerSDK
{
    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<RazerError> _init;
    private readonly delegate* unmanaged[Cdecl]<RazerError> _unInit;
    private readonly delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError> _createHeadsetEffect;
    private readonly delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError> _createChromaLinkEffect;
    private readonly delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError> _createKeyboardEffect;
    private readonly delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError> _createKeypadEffect;
    private readonly delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError> _createMouseEffect;
    private readonly delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError> _createMousepadEffect;
    private readonly delegate* unmanaged[Cdecl]<Guid, RazerError> _setEffect;
    private readonly delegate* unmanaged[Cdecl]<Guid, RazerError> _deleteEffect;

    /// <summary>
    /// Gets the library the functions are loaded from.
    /// </summary>
    internal NativeLibraryHandle Library { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="_RazerSDK"/> class.
    /// </summary>
    /// <param name="library">The loaded SDK.</param>
    /// <exception cref="EntryPointNotFoundException">A function is missing in the library.</exception>
    internal _RazerSDK(NativeLibraryHandle library)
    {
        this.Library = library;

        _init = (delegate* unmanaged[Cdecl]<RazerError>)library.GetExport("Init");
        _unInit = (delegate* unmanaged[Cdecl]<RazerError>)library.GetExport("UnInit");
        _createHeadsetEffect = (delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError>)library.GetExport("CreateHeadsetEffect");
        _createChromaLinkEffect = (delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError>)library.GetExport("CreateChromaLinkEffect");
        _createKeyboardEffect = (delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError>)library.GetExport("CreateKeyboardEffect");
        _createKeypadEffect = (delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError>)library.GetExport("CreateKeypadEffect");
        _createMouseEffect = (delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError>)library.GetExport("CreateMouseEffect");
        _createMousepadEffect = (delegate* unmanaged[Cdecl]<int, void*, Guid*, RazerError>)library.GetExport("CreateMousepadEffect");
        _setEffect = (delegate* unmanaged[Cdecl]<Guid, RazerError>)library.GetExport("SetEffect");
        _deleteEffect = (delegate* unmanaged[Cdecl]<Guid, RazerError>)library.GetExport("DeleteEffect");
    }

    #endregion

    #region Methods

    internal RazerError Init() => _init();

    internal RazerError UnInit() => _unInit();

    /// <summary>
    /// Creates a custom effect for the specified endpoint.
    /// </summary>
    /// <param name="endpoint">The endpoint, <see cref="RazerEndpointType.LaptopKeyboard"/> is written as <see cref="RazerEndpointType.Keyboard"/>.</param>
    /// <param name="effect">The effect struct of the endpoint.</param>
    /// <param name="effectId">Receives the id of the created effect.</param>
    /// <returns>The result of the call.</returns>
    internal RazerError CreateEffect(RazerEndpointType endpoint, void* effect, Guid* effectId)
        => endpoint switch
        {
            RazerEndpointType.Keyboard or RazerEndpointType.LaptopKeyboard => _createKeyboardEffect(_Defines.KEYBOARD_EFFECT_ID, effect, effectId),
            RazerEndpointType.Mouse => _createMouseEffect(_Defines.MOUSE_EFFECT_ID, effect, effectId),
            RazerEndpointType.Headset => _createHeadsetEffect(_Defines.HEADSET_EFFECT_ID, effect, effectId),
            RazerEndpointType.Mousepad => _createMousepadEffect(_Defines.MOUSEPAD_EFFECT_ID, effect, effectId),
            RazerEndpointType.Keypad => _createKeypadEffect(_Defines.KEYPAD_EFFECT_ID, effect, effectId),
            RazerEndpointType.ChromaLink => _createChromaLinkEffect(_Defines.CHROMALINK_EFFECT_ID, effect, effectId),
            _ => throw new ArgumentOutOfRangeException(nameof(endpoint), endpoint, "The Razer SDK does not support this endpoint.")
        };

    internal RazerError SetEffect(Guid effectId) => _setEffect(effectId);

    internal RazerError DeleteEffect(Guid effectId) => _deleteEffect(effectId);

    #endregion
}
