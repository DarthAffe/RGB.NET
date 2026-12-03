namespace RGB.NET.HID;

/// <summary>
/// Represents the kind of device a HID LampArray reports, as defined by the HID Lighting and Illumination usage page.
/// </summary>
public enum LampArrayKind
{
    /// <summary>
    /// The kind is not reported.
    /// </summary>
    Undefined = 0,

    /// <summary>
    /// A keyboard.
    /// </summary>
    Keyboard = 1,

    /// <summary>
    /// A mouse.
    /// </summary>
    Mouse = 2,

    /// <summary>
    /// A game controller.
    /// </summary>
    GameController = 3,

    /// <summary>
    /// A general peripheral, like a mousepad or a headset stand.
    /// </summary>
    Peripheral = 4,

    /// <summary>
    /// A scene, like a light strip or ambient lighting.
    /// </summary>
    Scene = 5,

    /// <summary>
    /// A notification device.
    /// </summary>
    Notification = 6,

    /// <summary>
    /// An internal PC case component.
    /// </summary>
    Chassis = 7,

    /// <summary>
    /// A wearable, like a watch.
    /// </summary>
    Wearable = 8,

    /// <summary>
    /// Furniture.
    /// </summary>
    Furniture = 9,

    /// <summary>
    /// An art object.
    /// </summary>
    Art = 10,

    /// <summary>
    /// A headset.
    /// </summary>
    Headset = 11,

    /// <summary>
    /// A microphone.
    /// </summary>
    Microphone = 12,

    /// <summary>
    /// A speaker.
    /// </summary>
    Speaker = 13
}
