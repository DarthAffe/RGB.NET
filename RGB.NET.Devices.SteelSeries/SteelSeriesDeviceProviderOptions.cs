using System;
using System.Linq;
using System.Threading;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.SteelSeries;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="SteelSeriesDeviceProvider"/>.
/// </summary>
public sealed class SteelSeriesDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the definitions of the devices the provider looks for.
    /// </summary>
    /// <remarks>
    /// Since the GameSense API does not report its devices, only defined devices are found.
    /// </remarks>
    /// <example>
    /// <code>
    /// options.DeviceDefinitions = SteelSeriesDeviceDefinitions.Default.With(SteelSeriesDeviceDefinitions.Load("my-devices.json"));
    /// options.DeviceDefinitions = SteelSeriesDeviceDefinitions.Default.With([new(SteelSeriesDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone))]);
    /// </code>
    /// </example>
    public HidDeviceDefinitions<SteelSeriesDeviceData> DeviceDefinitions { get; set; } = SteelSeriesDeviceDefinitions.Default;

    /// <summary>
    /// Gets or sets the path of the coreProps.json SteelSeries GG writes the address of the GameSense API to.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the default location on Windows or macOS is used.
    /// </remarks>
    public string? CorePropsPath { get; set; }

    /// <summary>
    /// Gets or sets the time a request to the GameSense API may take.
    /// </summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void Validate()
    {
        base.Validate();

        if (DeviceDefinitions == null) throw new ArgumentException($"Invalid provider options: {nameof(DeviceDefinitions)} cannot be null.");
        if ((RequestTimeout <= TimeSpan.Zero) && (RequestTimeout != Timeout.InfiniteTimeSpan)) throw new ArgumentException($"Invalid provider options: {nameof(RequestTimeout)} needs to be positive or infinite.");

        foreach (HidDeviceDefinition<SteelSeriesDeviceData> definition in DeviceDefinitions)
            if (GetError(definition.ProviderData) is { } error)
                throw new ArgumentException($"Invalid provider options: the device {definition.VendorId:X4}:{definition.ProductId:X4} {error}.");
    }

    /// <summary>
    /// Gets what is wrong with the specified data.
    /// </summary>
    /// <param name="data">The data to check.</param>
    /// <returns>The error, <c>null</c> if the data is valid.</returns>
    internal static string? GetError(SteelSeriesDeviceData? data)
        => data switch
        {
            null => $"has no {nameof(SteelSeriesDeviceData)}",
            { LedMapping: null } => "has no led mapping",
            _ when !Enum.IsDefined(data.DeviceType) => $"has the unknown device type '{data.DeviceType}'",
            _ when !data.LedMapping.Mappings.All(Enum.IsDefined) => "maps a led to an unknown zone",
            _ => null
        };

    #endregion
}
