using System.Collections.Immutable;
using System.Linq;
using System.Net;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.LIFX;

/// <inheritdoc />
/// <summary>
/// Represents the description of a LIFX-device.
/// </summary>
/// <remarks>
/// The hardware key is the serial number of the device "serial:{12 hex digits}", so it stays the same if its address changes.
/// </remarks>
public sealed record LifxDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private const string DEFAULT_NAME = "LIFX";

    /// <summary>
    /// The highest number of zones a device can have, limited by the stripe and matrix <see cref="LedId"/>s.
    /// </summary>
    internal const int MAX_ZONES = (LedId.LedStripe2048 - LedId.LedStripe1) + 1;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the address of the device, as configured or as found by the search.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the serial number of the device as 12 lowercase hex digits.
    /// </summary>
    public string SerialNumber { get; }

    /// <summary>
    /// Gets the id of the product in the LIFX product registry.
    /// </summary>
    /// <remarks>
    /// 0 if the device did not tell.
    /// </remarks>
    public int ProductId { get; }

    /// <summary>
    /// Gets the arrangement of the zones of the device.
    /// </summary>
    public LifxZoneLayout ZoneLayout { get; }

    /// <summary>
    /// Gets the number of zones of the device, each is a LED.
    /// </summary>
    public int ZoneCount { get; }

    /// <summary>
    /// Gets the number of zones the device reported.
    /// </summary>
    /// <remarks>
    /// It is higher than <see cref="ZoneCount"/> if the device has more than <see cref="MAX_ZONES"/>.
    /// </remarks>
    internal int ReportedZoneCount { get; }

    /// <summary>
    /// Gets the zones the device is driven with.
    /// </summary>
    internal LifxZones Zones { get; }

    /// <summary>
    /// Gets the serial number the device is addressed by.
    /// </summary>
    internal LifxSerial Serial { get; }

    /// <summary>
    /// Gets the endpoint the device receives messages on.
    /// </summary>
    internal IPEndPoint EndPoint { get; }

    #endregion

    #region Constructors

    internal LifxDeviceDescriptor(string provider, string address, LifxDeviceDefinition? definition, LifxSerial serial, string label, LifxZones zones, IPEndPoint endPoint)
        : base(new DeviceId(provider, GetHardwareKey(serial)), GetDeviceType(zones.Layout),
               definition?.Manufacturer ?? DEFAULT_NAME, definition?.Model ?? (string.IsNullOrWhiteSpace(label) ? DEFAULT_NAME : label))
    {
        this.Address = address;
        this.Serial = serial;
        this.SerialNumber = serial.ToString();
        this.ProductId = zones.ProductId;
        this.ZoneLayout = zones.Layout;
        this.ReportedZoneCount = zones.ZoneCount;
        this.Zones = Limit(zones);
        this.ZoneCount = Zones.ZoneCount;
        this.EndPoint = endPoint;

        LedId first = GetFirstLedId(ZoneLayout);
        LedSignature = LedSetSignature.From([.. Enumerable.Range(0, ZoneCount).Select(x => first + x)]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the hardware key of the device with the specified serial number.
    /// </summary>
    /// <param name="serial">The serial number.</param>
    /// <returns>The hardware key.</returns>
    internal static string GetHardwareKey(LifxSerial serial) => $"serial:{serial}";

    /// <summary>
    /// Gets the id of the first LED of a device with the specified layout, the others follow it.
    /// </summary>
    /// <param name="layout">The arrangement of the zones.</param>
    /// <returns>The id of the LED of the first zone.</returns>
    internal static LedId GetFirstLedId(LifxZoneLayout layout)
        => layout switch
        {
            LifxZoneLayout.Linear or LifxZoneLayout.ExtendedLinear => LedId.LedStripe1,
            LifxZoneLayout.Matrix => LedId.LedMatrix1,
            _ => LedId.Custom1
        };

    private static RGBDeviceType GetDeviceType(LifxZoneLayout layout)
        => layout switch
        {
            LifxZoneLayout.Linear or LifxZoneLayout.ExtendedLinear => RGBDeviceType.LedStripe,
            LifxZoneLayout.Matrix => RGBDeviceType.LedMatrix,
            _ => RGBDeviceType.Unknown
        };

    // A chain keeps the tiles that fit completely
    private static LifxZones Limit(LifxZones zones)
    {
        if (zones.ZoneCount <= MAX_ZONES) return zones;
        if (zones.Layout != LifxZoneLayout.Matrix) return zones with { ZoneCount = MAX_ZONES };

        int count = 0;
        ImmutableArray<LifxTile>.Builder tiles = ImmutableArray.CreateBuilder<LifxTile>();
        foreach (LifxTile tile in zones.Tiles)
        {
            if ((count + tile.ZoneCount) > MAX_ZONES) break;

            count += tile.ZoneCount;
            tiles.Add(tile);
        }

        return zones with { ZoneCount = count, Tiles = tiles.ToImmutable() };
    }

    #endregion
}
