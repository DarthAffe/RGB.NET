using RGB.NET.Core;

namespace RGB.NET.Devices.DynamicLighting;

/// <summary>
/// Contains the mappings of the kinds, keys and lamps of the proxy to device types and LED ids.
/// </summary>
internal static class LedMappings
{
    #region Constants

    // the virtual keys of the media keys don't depend on the layout, the proxy has no usage for them
    private const int VK_VOLUME_MUTE = 0xAD;
    private const int VK_VOLUME_DOWN = 0xAE;
    private const int VK_VOLUME_UP = 0xAF;
    private const int VK_MEDIA_NEXT_TRACK = 0xB0;
    private const int VK_MEDIA_PREV_TRACK = 0xB1;
    private const int VK_MEDIA_STOP = 0xB2;
    private const int VK_MEDIA_PLAY_PAUSE = 0xB3;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the device type and the LED ids of the specified kind of the proxy.
    /// </summary>
    /// <param name="kind">The kind, like "keyboard". Kinds RGB.NET has no type for and kinds of newer proxies are unknown.</param>
    /// <returns>The device type and the range of LED ids the lamps are numbered in.</returns>
    public static (RGBDeviceType deviceType, LedIdRange leds) GetDeviceType(string kind)
        => kind switch
        {
            "keyboard" => (RGBDeviceType.Keyboard, new LedIdRange(LedId.Keyboard_Custom1, 128)),
            "mouse" => (RGBDeviceType.Mouse, new LedIdRange(LedId.Mouse1, 128)),
            "gameController" => (RGBDeviceType.GameController, new LedIdRange(LedId.GameController1, 128)),
            "chassis" => (RGBDeviceType.Chassis, new LedIdRange(LedId.Chassis1, 128)),
            "wearable" => (RGBDeviceType.Wearable, new LedIdRange(LedId.Wearable1, 128)),
            "furniture" => (RGBDeviceType.Furniture, new LedIdRange(LedId.Furniture1, 128)),
            "art" => (RGBDeviceType.Art, new LedIdRange(LedId.Art1, 128)),
            "headset" => (RGBDeviceType.Headset, new LedIdRange(LedId.Headset1, 128)),
            "speaker" => (RGBDeviceType.Speaker, new LedIdRange(LedId.Speaker1, 128)),

            // undefined, peripheral, scene, notification and microphone
            _ => (RGBDeviceType.Unknown, new LedIdRange(LedId.Unknown1, 1024))
        };

    /// <summary>
    /// Gets the LED of the key a lamp sits under.
    /// </summary>
    /// <param name="usage">The HID keyboard usage of the key, 0 for none.</param>
    /// <param name="virtualKey">The virtual key of the key, 0 for none. Only the media keys are taken from it, the others depend on the layout.</param>
    /// <returns>The LED, <c>null</c> if the lamp sits under no key RGB.NET knows.</returns>
    public static LedId? GetKey(int usage, int virtualKey) => GetKeyOfUsage(usage) ?? GetKeyOfVirtualKey(virtualKey);

    private static LedId? GetKeyOfVirtualKey(int virtualKey)
        => virtualKey switch
        {
            VK_VOLUME_MUTE => LedId.Keyboard_MediaMute,
            VK_VOLUME_DOWN => LedId.Keyboard_MediaVolumeDown,
            VK_VOLUME_UP => LedId.Keyboard_MediaVolumeUp,
            VK_MEDIA_NEXT_TRACK => LedId.Keyboard_MediaNextTrack,
            VK_MEDIA_PREV_TRACK => LedId.Keyboard_MediaPreviousTrack,
            VK_MEDIA_STOP => LedId.Keyboard_MediaStop,
            VK_MEDIA_PLAY_PAUSE => LedId.Keyboard_MediaPlay,
            _ => null
        };

    // the keyboard page (0x07) of the HID usage tables, the LED ids are named like it
    private static LedId? GetKeyOfUsage(int usage)
        => usage switch
        {
            >= 0x04 and <= 0x1D => GetLetter(usage - 0x04),
            0x1E => LedId.Keyboard_1,
            0x1F => LedId.Keyboard_2,
            0x20 => LedId.Keyboard_3,
            0x21 => LedId.Keyboard_4,
            0x22 => LedId.Keyboard_5,
            0x23 => LedId.Keyboard_6,
            0x24 => LedId.Keyboard_7,
            0x25 => LedId.Keyboard_8,
            0x26 => LedId.Keyboard_9,
            0x27 => LedId.Keyboard_0,
            0x28 => LedId.Keyboard_Enter,
            0x29 => LedId.Keyboard_Escape,
            0x2A => LedId.Keyboard_Backspace,
            0x2B => LedId.Keyboard_Tab,
            0x2C => LedId.Keyboard_Space,
            0x2D => LedId.Keyboard_MinusAndUnderscore,
            0x2E => LedId.Keyboard_EqualsAndPlus,
            0x2F => LedId.Keyboard_BracketLeft,
            0x30 => LedId.Keyboard_BracketRight,
            0x31 => LedId.Keyboard_Backslash,
            0x32 => LedId.Keyboard_NonUsTilde,
            0x33 => LedId.Keyboard_SemicolonAndColon,
            0x34 => LedId.Keyboard_ApostropheAndDoubleQuote,
            0x35 => LedId.Keyboard_GraveAccentAndTilde,
            0x36 => LedId.Keyboard_CommaAndLessThan,
            0x37 => LedId.Keyboard_PeriodAndBiggerThan,
            0x38 => LedId.Keyboard_SlashAndQuestionMark,
            0x39 => LedId.Keyboard_CapsLock,
            >= 0x3A and <= 0x45 => LedId.Keyboard_F1 + (usage - 0x3A),
            0x46 => LedId.Keyboard_PrintScreen,
            0x47 => LedId.Keyboard_ScrollLock,
            0x48 => LedId.Keyboard_PauseBreak,
            0x49 => LedId.Keyboard_Insert,
            0x4A => LedId.Keyboard_Home,
            0x4B => LedId.Keyboard_PageUp,
            0x4C => LedId.Keyboard_Delete,
            0x4D => LedId.Keyboard_End,
            0x4E => LedId.Keyboard_PageDown,
            0x4F => LedId.Keyboard_ArrowRight,
            0x50 => LedId.Keyboard_ArrowLeft,
            0x51 => LedId.Keyboard_ArrowDown,
            0x52 => LedId.Keyboard_ArrowUp,
            0x53 => LedId.Keyboard_NumLock,
            0x54 => LedId.Keyboard_NumSlash,
            0x55 => LedId.Keyboard_NumAsterisk,
            0x56 => LedId.Keyboard_NumMinus,
            0x57 => LedId.Keyboard_NumPlus,
            0x58 => LedId.Keyboard_NumEnter,
            0x59 => LedId.Keyboard_Num1,
            0x5A => LedId.Keyboard_Num2,
            0x5B => LedId.Keyboard_Num3,
            0x5C => LedId.Keyboard_Num4,
            0x5D => LedId.Keyboard_Num5,
            0x5E => LedId.Keyboard_Num6,
            0x5F => LedId.Keyboard_Num7,
            0x60 => LedId.Keyboard_Num8,
            0x61 => LedId.Keyboard_Num9,
            0x62 => LedId.Keyboard_Num0,
            0x63 => LedId.Keyboard_NumPeriodAndDelete,
            0x64 => LedId.Keyboard_NonUsBackslash,
            0x65 => LedId.Keyboard_Application,
            0x7F => LedId.Keyboard_MediaMute,
            0x80 => LedId.Keyboard_MediaVolumeUp,
            0x81 => LedId.Keyboard_MediaVolumeDown,
            0x85 => LedId.Keyboard_NumComma,
            0x87 => LedId.Keyboard_International1,
            0x88 => LedId.Keyboard_International2,
            0x89 => LedId.Keyboard_International3,
            0x8A => LedId.Keyboard_International4,
            0x8B => LedId.Keyboard_International5,
            0x90 => LedId.Keyboard_Lang1,
            0x91 => LedId.Keyboard_Lang2,
            0xB0 => LedId.Keyboard_Num00,
            0xE0 => LedId.Keyboard_LeftCtrl,
            0xE1 => LedId.Keyboard_LeftShift,
            0xE2 => LedId.Keyboard_LeftAlt,
            0xE3 => LedId.Keyboard_LeftGui,
            0xE4 => LedId.Keyboard_RightCtrl,
            0xE5 => LedId.Keyboard_RightShift,
            0xE6 => LedId.Keyboard_RightAlt,
            0xE7 => LedId.Keyboard_RightGui,
            _ => null
        };

    // the letters are in the order of a keyboard in LedId
    private static LedId GetLetter(int letter)
        => letter switch
        {
            0 => LedId.Keyboard_A,
            1 => LedId.Keyboard_B,
            2 => LedId.Keyboard_C,
            3 => LedId.Keyboard_D,
            4 => LedId.Keyboard_E,
            5 => LedId.Keyboard_F,
            6 => LedId.Keyboard_G,
            7 => LedId.Keyboard_H,
            8 => LedId.Keyboard_I,
            9 => LedId.Keyboard_J,
            10 => LedId.Keyboard_K,
            11 => LedId.Keyboard_L,
            12 => LedId.Keyboard_M,
            13 => LedId.Keyboard_N,
            14 => LedId.Keyboard_O,
            15 => LedId.Keyboard_P,
            16 => LedId.Keyboard_Q,
            17 => LedId.Keyboard_R,
            18 => LedId.Keyboard_S,
            19 => LedId.Keyboard_T,
            20 => LedId.Keyboard_U,
            21 => LedId.Keyboard_V,
            22 => LedId.Keyboard_W,
            23 => LedId.Keyboard_X,
            24 => LedId.Keyboard_Y,
            _ => LedId.Keyboard_Z
        };

    #endregion
}

/// <summary>
/// Represents the LED ids lamps are numbered in. Lamps that don't fit continue in <see cref="LedId.Custom1"/>.
/// </summary>
/// <param name="First">The first id.</param>
/// <param name="Count">The number of ids.</param>
internal readonly record struct LedIdRange(LedId First, int Count)
{
    /// <summary>
    /// Gets the id of the specified lamp.
    /// </summary>
    /// <param name="index">The index of the lamp in the range, starting at 0.</param>
    /// <returns>The id.</returns>
    public LedId Get(int index) => index < Count ? First + index : LedId.Custom1 + (index - Count);
}
