using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RGB.NET.Devices.DynamicLighting;

/// <summary>
/// Represents a device as the proxy describes it in 'welcome' and 'deviceAdded'.
/// </summary>
/// <remarks>
/// Lengths are millimeters, durations milliseconds. Fields the provider does not know are ignored, like the protocol asks for.
/// </remarks>
internal class ProxyDevice
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the handle of the device.
    /// </summary>
    /// <remarks>
    /// It is unique while the proxy runs and never used again.
    /// </remarks>
    public int Device { get; set; }

    /// <summary>
    /// Gets or sets the Windows device interface id.
    /// </summary>
    /// <remarks>
    /// It stays the same across restarts of the proxy.
    /// </remarks>
    public string Id { get; set; } = "";

    /// <summary>
    /// Gets or sets the name Windows shows.
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// Gets or sets the USB/HID vendor id.
    /// </summary>
    public int VendorId { get; set; }

    /// <summary>
    /// Gets or sets the USB/HID product id.
    /// </summary>
    public int ProductId { get; set; }

    /// <summary>
    /// Gets or sets the hardware version.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// Gets or sets the kind of the device, like "keyboard".
    /// </summary>
    public string Kind { get; set; } = "";

    /// <summary>
    /// Gets or sets the bounding box of the device.
    /// </summary>
    public ProxySize Size { get; set; } = new();

    /// <summary>
    /// Gets or sets the shortest time between two frames the device takes.
    /// </summary>
    public double MinUpdateInterval { get; set; }

    /// <summary>
    /// Gets or sets whether the colors sent to the device are shown, <c>null</c> while nobody claims it.
    /// </summary>
    public bool? Available { get; set; }

    /// <summary>
    /// Gets or sets who claimed the device, <c>null</c> if nobody did.
    /// </summary>
    public ProxyOwner? Owner { get; set; }

    /// <summary>
    /// Gets or sets the lamps in index order.
    /// </summary>
    public List<ProxyLamp> Lamps { get; set; } = [];

    #endregion

    #region Methods

    /// <summary>
    /// Creates a copy of this device with the specified availability and owner, as a 'deviceChanged' reports them.
    /// </summary>
    /// <param name="available">The availability.</param>
    /// <param name="owner">The owner.</param>
    /// <returns>The copy.</returns>
    public ProxyDevice With(bool? available, ProxyOwner? owner)
        => new()
           {
               Device = Device,
               Id = Id,
               Name = Name,
               VendorId = VendorId,
               ProductId = ProductId,
               Version = Version,
               Kind = Kind,
               Size = Size,
               MinUpdateInterval = MinUpdateInterval,
               Available = available,
               Owner = owner,
               Lamps = Lamps
           };

    #endregion
}

/// <inheritdoc />
/// <summary>
/// Represents any message the proxy sends.
/// </summary>
/// <remarks>
/// The fields of the type it has are set, the others keep their defaults.
/// A 'deviceAdded' carries the fields of the device it describes, so it is a <see cref="ProxyDevice"/> itself.
/// </remarks>
internal sealed class ProxyMessage : ProxyDevice
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the type of the message, like "welcome".
    /// </summary>
    public string Type { get; set; } = "";

    /// <summary>
    /// Gets or sets the protocol version of a 'welcome'.
    /// </summary>
    public int Protocol { get; set; }

    /// <summary>
    /// Gets or sets the version of the proxy in a 'welcome'.
    /// </summary>
    public string Proxy { get; set; } = "";

    /// <summary>
    /// Gets or sets the devices of a 'welcome'.
    /// </summary>
    public List<ProxyDevice> Devices { get; set; } = [];

    /// <summary>
    /// Gets or sets the code of an 'error', like "claimed".
    /// </summary>
    public string Code { get; set; } = "";

    /// <summary>
    /// Gets or sets the text of an 'error'.
    /// </summary>
    public string Message { get; set; } = "";

    /// <summary>
    /// Gets or sets the type of the request an 'error' answers, if it is known.
    /// </summary>
    public string? Request { get; set; }

    /// <summary>
    /// Gets or sets the protocol versions the proxy speaks, in an 'error' about an unsupported one.
    /// </summary>
    public List<int>? Supported { get; set; }

    #endregion
}

/// <summary>
/// Represents the bounding box of a device.
/// </summary>
internal sealed class ProxySize
{
    public double Width { get; set; }

    public double Height { get; set; }

    public double Depth { get; set; }
}

/// <summary>
/// Represents the client that claimed a device.
/// </summary>
internal sealed class ProxyOwner
{
    /// <summary>
    /// Gets or sets the name the client gave in its 'hello'.
    /// </summary>
    public string Client { get; set; } = "";

    /// <summary>
    /// Gets or sets whether it is the session that receives the message.
    /// </summary>
    public bool You { get; set; }
}

/// <summary>
/// Represents a lamp of a device.
/// </summary>
internal sealed class ProxyLamp
{
    /// <summary>
    /// Gets or sets the horizontal position from the left of the bounding box.
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// Gets or sets the vertical position from the top of the bounding box.
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// Gets or sets the position from the front of the bounding box.
    /// </summary>
    public double Z { get; set; }

    /// <summary>
    /// Gets or sets what the lamp is for, like "control".
    /// </summary>
    public List<string> Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the color of a lamp that can only be dimmed, as "RRGGBB".
    /// </summary>
    public string? FixedColor { get; set; }

    /// <summary>
    /// Gets or sets the Windows virtual key of the key the lamp is under, 0 for none.
    /// </summary>
    public int VirtualKey { get; set; }

    /// <summary>
    /// Gets or sets the HID keyboard usage of the key the lamp is under, 0 for none.
    /// </summary>
    public int Usage { get; set; }
}

/// <summary>
/// Represents the source generated serializer of the messages of the proxy.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ProxyMessage))]
internal sealed partial class ProxyJsonContext : JsonSerializerContext;
