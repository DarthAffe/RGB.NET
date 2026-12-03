using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Dynamic Lighting device the proxy offers.
/// </summary>
/// <remarks>
/// The hardware key is the Windows device interface id, it stays the same across restarts of the proxy and replugs into the same port.
/// Every lamp is an LED of 10 x 10 mm centered on the lamp. Lamps under a key get the LED of the key, the others are numbered in the range of the device type.
/// </remarks>
public sealed record DynamicLightingDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private const string MANUFACTURER = "Dynamic Lighting";
    private const float LED_SIZE = 10;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the handle of the device in the session of the proxy it was found in. A replugged device gets a new one.
    /// </summary>
    public int Handle { get; }

    /// <summary>
    /// Gets the Windows device interface id of the device.
    /// </summary>
    public string InterfaceId { get; }

    /// <summary>
    /// Gets the kind of the device as the proxy reports it, like "keyboard".
    /// </summary>
    public string Kind { get; }

    /// <summary>
    /// Gets the USB/HID vendor id.
    /// </summary>
    public int VendorId { get; }

    /// <summary>
    /// Gets the USB/HID product id.
    /// </summary>
    public int ProductId { get; }

    /// <summary>
    /// Gets the hardware version (USB bcdDevice).
    /// </summary>
    public int HardwareVersion { get; }

    /// <summary>
    /// Gets the shortest time between two frames the device takes.
    /// </summary>
    public TimeSpan MinUpdateInterval { get; }

    /// <summary>
    /// Gets the number of lamps of the device.
    /// </summary>
    public int LampCount => Leds.Length;

    /// <summary>
    /// Gets the LEDs of the device in lamp order.
    /// </summary>
    internal ImmutableArray<DynamicLightingLed> Leds { get; }

    /// <summary>
    /// Gets the mapping of the LEDs to the index of their lamp.
    /// </summary>
    internal LedMapping<int> LedMapping { get; }

    #endregion

    #region Constructors

    private DynamicLightingDeviceDescriptor(string provider, ProxyDevice device, RGBDeviceType deviceType, ImmutableArray<DynamicLightingLed> leds)
        : base(GetId(provider, device.Id), deviceType, MANUFACTURER, string.IsNullOrWhiteSpace(device.Name) ? "LampArray" : device.Name.Trim())
    {
        this.Handle = device.Device;
        this.InterfaceId = device.Id;
        this.Kind = device.Kind;
        this.VendorId = device.VendorId;
        this.ProductId = device.ProductId;
        this.HardwareVersion = device.Version;
        this.MinUpdateInterval = TimeSpan.FromMilliseconds(Math.Max(0, device.MinUpdateInterval));
        this.Leds = leds;

        LedMapping<int> mapping = new();
        foreach (DynamicLightingLed led in leds)
            mapping.Add(led.Id, led.Index);
        LedMapping = mapping.Freeze();

        // a device that comes back with other lamps or other lamp indices gets a new device
        LedSignature = LedSetSignature.From(LedMapping);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the id of the device with the specified Windows device interface id.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="interfaceId">The Windows device interface id.</param>
    /// <returns>The id.</returns>
    internal static DeviceId GetId(string provider, string interfaceId) => new(provider, $"interface:{interfaceId}");

    /// <summary>
    /// Describes the specified device of the proxy.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="device">The device as the proxy describes it.</param>
    /// <returns>The description, <c>null</c> if the device has no lamps or no id.</returns>
    internal static DynamicLightingDeviceDescriptor? Create(string provider, ProxyDevice device)
    {
        if (string.IsNullOrWhiteSpace(device.Id) || (device.Lamps.Count == 0)) return null;

        (RGBDeviceType deviceType, LedIdRange range) = LedMappings.GetDeviceType(device.Kind);
        return new DynamicLightingDeviceDescriptor(provider, device, deviceType, CreateLeds(device.Lamps, deviceType == RGBDeviceType.Keyboard, range));
    }

    private static ImmutableArray<DynamicLightingLed> CreateLeds(List<ProxyLamp> lamps, bool isKeyboard, LedIdRange range)
    {
        // the LEDs are centered on the lamps, a lamp at the edge would put its LED outside
        float offsetX = (float)Math.Min(0, lamps.Min(x => x.X) - (LED_SIZE / 2));
        float offsetY = (float)Math.Min(0, lamps.Min(x => x.Y) - (LED_SIZE / 2));

        HashSet<LedId> keys = [];
        ImmutableArray<DynamicLightingLed>.Builder leds = ImmutableArray.CreateBuilder<DynamicLightingLed>(lamps.Count);
        int numbered = 0;
        for (int i = 0; i < lamps.Count; i++)
        {
            ProxyLamp lamp = lamps[i];

            // the first lamp under a key gets it, the others are numbered
            LedId id = isKeyboard && (LedMappings.GetKey(lamp.Usage, lamp.VirtualKey) is { } key) && keys.Add(key) ? key : range.Get(numbered++);

            Point location = new((float)lamp.X - (LED_SIZE / 2) - offsetX, (float)lamp.Y - (LED_SIZE / 2) - offsetY);
            leds.Add(new DynamicLightingLed(id, i, location, new Size(LED_SIZE)));
        }

        return leds.MoveToImmutable();
    }

    #endregion
}

/// <summary>
/// Represents an LED of a Dynamic Lighting device.
/// </summary>
/// <param name="Id">The id of the LED.</param>
/// <param name="Index">The index of the lamp.</param>
/// <param name="Location">The location of the LED in the device.</param>
/// <param name="Size">The size of the LED.</param>
internal readonly record struct DynamicLightingLed(LedId Id, int Index, Point Location, Size Size);
