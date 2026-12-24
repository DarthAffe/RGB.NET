using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc />
/// <summary>
/// Represents the description of an OpenRGB-device.
/// </summary>
/// <remarks>
/// The hardware key of a controller is "server:{server key}/{controller key}", see <see cref="OpenRGBServerDefinition.Key"/> and <see cref="GetControllerKey"/>.
/// Controllers split by zones or segments get a device per zone "{hardware key}/zone:{index}" or segment "{hardware key}/zone:{index}/segment:{index}".
/// </remarks>
public sealed record OpenRGBDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private const string DEFAULT_MANUFACTURER = "OpenRGB";
    private const float LED_SPACING = 20;

    private static readonly Size LED_SIZE = new(19);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the key of the server the device belongs to.
    /// </summary>
    public string ServerKey { get; }

    /// <summary>
    /// Gets the key of the controller the device belongs to on the server.
    /// </summary>
    public string ControllerKey { get; }

    /// <summary>
    /// Gets the description of the controller as reported by OpenRGB.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the version of the controller as reported by OpenRGB, usually the firmware version.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets the serial of the controller as reported by OpenRGB.
    /// </summary>
    /// <remarks>
    /// It is empty for many devices.
    /// </remarks>
    public string Serial { get; }

    /// <summary>
    /// Gets the location of the controller as reported by OpenRGB.
    /// </summary>
    /// <remarks>
    /// That is the HID path, I2C address or IP of the device.
    /// </remarks>
    public string Location { get; }

    /// <summary>
    /// Gets the name of the zone if the device is a zone or a segment of a controller.
    /// </summary>
    public string? Zone { get; }

    /// <summary>
    /// Gets the name of the segment if the device is a segment of a zone.
    /// </summary>
    public string? Segment { get; }

    /// <summary>
    /// Gets the index of the first LED of the device in the LEDs of the controller.
    /// </summary>
    public int LedOffset { get; }

    /// <summary>
    /// Gets the LEDs of the device.
    /// </summary>
    internal ImmutableArray<OpenRGBLed> Leds { get; }

    /// <summary>
    /// Gets the number of LEDs that are left out because there are no ids left for them.
    /// </summary>
    internal int SkippedLedCount { get; }

    /// <summary>
    /// Gets the mapping of the LEDs to their index in the device.
    /// </summary>
    internal LedMapping<int> LedMapping { get; }

    #endregion

    #region Constructors

    private OpenRGBDeviceDescriptor(string provider, string hardwareKey, string serverKey, string controllerKey, OpenRGBControllerData data, RGBDeviceType deviceType, string model,
                                    string? zone, string? segment, int ledOffset, LayoutBuilder layout)
        : base(new DeviceId(provider, hardwareKey), deviceType, GetManufacturer(data), model)
    {
        this.ServerKey = serverKey;
        this.ControllerKey = controllerKey;
        this.Description = data.Description;
        this.Version = data.Version;
        this.Serial = data.Serial;
        this.Location = data.Location;
        this.Zone = zone;
        this.Segment = segment;
        this.LedOffset = ledOffset;
        this.Leds = layout.Build();
        this.SkippedLedCount = layout.SkippedCount;

        LedMapping<int> mapping = new();
        foreach (OpenRGBLed led in Leds)
            mapping.Add(led.Id, led.Index);
        LedMapping = mapping.Freeze();

        LedSignature = LedSetSignature.From(LedMapping);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Describes the devices of the specified controller.
    /// </summary>
    /// <remarks>
    /// Controllers with segments and controllers of the specified device types are split into a device per zone, or per segment if the zone has segments.
    /// All others are one device with every zone in its own row.
    /// </remarks>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="serverKey">The key of the server, see <see cref="OpenRGBServerDefinition.Key"/>.</param>
    /// <param name="controllerKey">The key of the controller, see <see cref="GetControllerKey"/>.</param>
    /// <param name="data">The data of the controller.</param>
    /// <param name="perZoneDeviceTypes">The device types split into a device per zone.</param>
    /// <returns>The descriptions. Zones and segments without LEDs are left out.</returns>
    /// <exception cref="InvalidDataException">The zones have more LEDs than the controller.</exception>
    internal static IEnumerable<OpenRGBDeviceDescriptor> Describe(string provider, string serverKey, string controllerKey, OpenRGBControllerData data, RGBDeviceType perZoneDeviceTypes)
    {
        int zoneLedCount = 0;
        bool hasSegments = false;
        foreach (OpenRGBZoneData zone in data.Zones)
        {
            // Checked per zone, the sum of the counts could overflow
            if (zone.LedCount > (data.LedNames.Length - zoneLedCount))
                throw new InvalidDataException($"The zones of the controller '{data.Name}' have more LEDs than the controller ({data.LedNames.Length}).");

            zoneLedCount += zone.LedCount;
            hasSegments |= !zone.Segments.IsEmpty;
        }

        return zoneLedCount == 0 ? [] : DescribeLeds(provider, serverKey, controllerKey, data, hasSegments || ((perZoneDeviceTypes & GetDeviceType(data.Type)) != 0));
    }

    private static IEnumerable<OpenRGBDeviceDescriptor> DescribeLeds(string provider, string serverKey, string controllerKey, OpenRGBControllerData data, bool splitByZones)
    {
        RGBDeviceType deviceType = GetDeviceType(data.Type);
        string model = GetModel(data);
        string hardwareKey = $"server:{serverKey}/{controllerKey}";

        if (!splitByZones)
        {
            LayoutBuilder layout = new(deviceType);
            float y = 0;
            int zoneOffset = 0;
            foreach (OpenRGBZoneData zone in data.Zones)
            {
                y += layout.AddZone(data, zone, zoneOffset, zoneOffset, y) + LED_SPACING;
                zoneOffset += zone.LedCount;
            }

            yield return new OpenRGBDeviceDescriptor(provider, hardwareKey, serverKey, controllerKey, data, deviceType, model, null, null, 0, layout);
            yield break;
        }

        int offset = 0;
        for (int zoneIndex = 0; zoneIndex < data.Zones.Length; zoneIndex++)
        {
            OpenRGBZoneData zone = data.Zones[zoneIndex];
            int zoneOffset = offset;
            offset += zone.LedCount;

            if (zone.LedCount <= 0) continue;

            string zoneKey = $"{hardwareKey}/zone:{zoneIndex}";
            if (zone.Segments.IsEmpty)
            {
                LayoutBuilder layout = new(deviceType);
                layout.AddZone(data, zone, zoneOffset, 0, 0);

                yield return new OpenRGBDeviceDescriptor(provider, zoneKey, serverKey, controllerKey, data, deviceType, Join(model, zone.Name), zone.Name, null, zoneOffset, layout);
                continue;
            }

            for (int segmentIndex = 0; segmentIndex < zone.Segments.Length; segmentIndex++)
            {
                OpenRGBSegmentData segment = zone.Segments[segmentIndex];
                if ((segment.LedCount <= 0) || (segment.Start > (zone.LedCount - segment.LedCount))) continue;

                LayoutBuilder layout = new(deviceType);
                for (int i = 0; i < segment.LedCount; i++)
                    layout.Add(null, i, LED_SPACING * i, 0);

                yield return new OpenRGBDeviceDescriptor(provider, $"{zoneKey}/segment:{segmentIndex}", serverKey, controllerKey, data, deviceType, Join(model, segment.Name),
                                                         zone.Name, segment.Name, zoneOffset + segment.Start, layout);
            }
        }
    }

    /// <summary>
    /// Gets the key the specified controller is known by.
    /// </summary>
    /// <remarks>
    /// It is made of its location and serial, or its name if it has neither.
    /// A location or serial with control characters is left out, it is garbage that could change with every start. They are removed from the name.
    /// Controllers with the same key on one server get "#2", "#3" … appended by the provider in the order the server reports them.
    /// </remarks>
    /// <param name="data">The data of the controller.</param>
    /// <returns>The key.</returns>
    internal static string GetControllerKey(OpenRGBControllerData data)
    {
        string location = GetKeyPart(data.Location);
        string serial = GetKeyPart(data.Serial);

        return (location.Length, serial.Length) switch
        {
            (0, 0) => $"name:{DeviceId.RemoveControlCharacters(data.Name).Trim()}",
            (_, 0) => $"location:{location}",
            (0, _) => $"serial:{serial}",
            _ => $"location:{location}/serial:{serial}"
        };
    }

    private static string GetKeyPart(string value)
    {
        string trimmed = value.Trim();
        return DeviceId.IsValidHardwareKey(trimmed) ? trimmed : string.Empty;
    }

    /// <summary>
    /// Gets the device type of the specified OpenRGB device type.
    /// </summary>
    /// <param name="type">The OpenRGB device type.</param>
    /// <returns>The device type. Unknown types are <see cref="RGBDeviceType.Unknown"/>.</returns>
    internal static RGBDeviceType GetDeviceType(int type)
        => type switch
        {
            0 => RGBDeviceType.Mainboard,
            1 => RGBDeviceType.DRAM,
            2 => RGBDeviceType.GraphicsCard,
            3 => RGBDeviceType.Cooler,
            4 => RGBDeviceType.LedStripe,
            5 => RGBDeviceType.Keyboard,
            6 => RGBDeviceType.Mouse,
            7 => RGBDeviceType.Mousepad,
            8 => RGBDeviceType.Headset,
            9 => RGBDeviceType.HeadsetStand,
            10 => RGBDeviceType.GameController,
            12 => RGBDeviceType.Speaker,

            // Only known by OpenRGB 1.0 and later, older servers end at 14 (unknown)
            15 => RGBDeviceType.Chassis,
            18 => RGBDeviceType.Keypad,
            20 => RGBDeviceType.Monitor,
            _ => RGBDeviceType.Unknown
        };

    private static (LedId first, LedId last) GetLedIds(RGBDeviceType type)
        => type switch
        {
            RGBDeviceType.Mouse => (LedId.Mouse1, LedId.Mouse128),
            RGBDeviceType.Headset => (LedId.Headset1, LedId.Headset128),
            RGBDeviceType.Mousepad => (LedId.Mousepad1, LedId.Mousepad128),
            RGBDeviceType.LedStripe => (LedId.LedStripe1, LedId.LedStripe2048),
            RGBDeviceType.Mainboard => (LedId.Mainboard1, LedId.Mainboard512),
            RGBDeviceType.GraphicsCard => (LedId.GraphicsCard1, LedId.GraphicsCard128),
            RGBDeviceType.DRAM => (LedId.DRAM1, LedId.DRAM128),
            RGBDeviceType.HeadsetStand => (LedId.HeadsetStand1, LedId.HeadsetStand128),
            RGBDeviceType.Keypad => (LedId.Keypad1, LedId.Keypad128),
            RGBDeviceType.Speaker => (LedId.Speaker1, LedId.Speaker128),
            RGBDeviceType.Cooler => (LedId.Cooler1, LedId.Cooler128),
            RGBDeviceType.GameController => (LedId.GameController1, LedId.GameController128),
            RGBDeviceType.Chassis => (LedId.Chassis1, LedId.Chassis128),
            RGBDeviceType.Keyboard => (LedId.Keyboard_Custom1, LedId.Keyboard_Custom128),
            _ => (LedId.Custom1, LedId.Custom1024)
        };

    private static string GetManufacturer(OpenRGBControllerData data) => string.IsNullOrWhiteSpace(data.Vendor) ? DEFAULT_MANUFACTURER : data.Vendor.Trim();

    // OpenRGB puts the vendor in front of most names
    private static string GetModel(OpenRGBControllerData data)
    {
        string model = string.IsNullOrWhiteSpace(data.Vendor) ? data.Name.Trim() : data.Name.Replace(data.Vendor, string.Empty).Trim();
        return model.Length > 0 ? model : data.Name.Trim();
    }

    private static string Join(string model, string name) => string.IsNullOrWhiteSpace(name) ? model : $"{model} {name.Trim()}";

    #endregion

    private sealed class LayoutBuilder(RGBDeviceType deviceType)
    {
        private readonly HashSet<LedId> _usedIds = [];
        private readonly ImmutableArray<OpenRGBLed>.Builder _leds = ImmutableArray.CreateBuilder<OpenRGBLed>();
        private readonly IEnumerator<LedId> _nextIds = EnumerateLedIds(deviceType).GetEnumerator();

        public int SkippedCount { get; private set; }

        // LEDs that do not fit into the ids of the type continue in the general ones
        private static IEnumerable<LedId> EnumerateLedIds(RGBDeviceType deviceType)
        {
            foreach ((LedId first, LedId last) in new[] { GetLedIds(deviceType), (LedId.Custom1, LedId.Custom1024), (LedId.Unknown1, LedId.Unknown1024) })
                for (LedId id = first; id <= last; id++)
                    yield return id;
        }

        /// <summary>
        /// Adds the LEDs of a zone.
        /// </summary>
        /// <remarks>
        /// Matrix zones are placed at their position in the matrix, all others in a row.
        /// </remarks>
        /// <returns>The height the zone takes beyond its first row.</returns>
        public float AddZone(OpenRGBControllerData data, OpenRGBZoneData zone, int zoneOffset, int indexOffset, float y)
        {
            if (zone.Matrix is not { } matrix)
            {
                for (int i = 0; i < zone.LedCount; i++)
                    Add(null, indexOffset + i, LED_SPACING * i, y);

                return 0;
            }

            for (int row = 0; row < matrix.Height; row++)
                for (int column = 0; column < matrix.Width; column++)
                {
                    uint index = matrix.Indices[(row * matrix.Width) + column];
                    if ((index == OpenRGBMatrixMap.EMPTY) || (index >= (uint)zone.LedCount)) continue;

                    LedId? id = LedMappings.DEFAULT.TryGetValue(data.LedNames[zoneOffset + (int)index], out LedId mapped) ? mapped : null;
                    Add(id, indexOffset + (int)index, LED_SPACING * column, y + (LED_SPACING * row));
                }

            return matrix.Height * LED_SPACING;
        }

        // Names can map to the same id (like the ANSI and ISO enter), the others get the next free id
        public void Add(LedId? id, int index, float x, float y)
        {
            while ((id is not { } ledId) || !_usedIds.Add(ledId))
            {
                if (!_nextIds.MoveNext())
                {
                    SkippedCount++;
                    return;
                }

                id = _nextIds.Current;
            }

            _leds.Add(new OpenRGBLed(id.Value, index, new Point(x, y), LED_SIZE));
        }

        public ImmutableArray<OpenRGBLed> Build() => _leds.ToImmutable();
    }
}

/// <summary>
/// Represents a LED of an OpenRGB-device.
/// </summary>
/// <param name="Id">The id of the LED.</param>
/// <param name="Index">The index of the LED in the device.</param>
/// <param name="Location">The location of the LED.</param>
/// <param name="Size">The size of the LED.</param>
internal readonly record struct OpenRGBLed(LedId Id, int Index, Point Location, Size Size);
