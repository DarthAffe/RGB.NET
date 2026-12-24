using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="LogitechDeviceProvider"/>.
/// </summary>
public sealed class LogitechDeviceProviderOptions : NativeSdkProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the definitions of the wired devices the provider looks for.
    /// </summary>
    /// <remarks>
    /// Since the Logitech-SDK does not report its devices, only defined devices are found.
    /// </remarks>
    /// <example>
    /// <code>
    /// options.DeviceDefinitions = LogitechDeviceDefinitions.Default.With(LogitechDeviceDefinitions.Load("my-devices.json"));
    /// options.DeviceDefinitions = LogitechDeviceDefinitions.Default.With([new(LogitechDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new LogitechZoneData(LedMappings.ZoneMouse, LogitechDeviceType.Mouse, 2))]);
    /// </code>
    /// </example>
    public HidDeviceDefinitions<LogitechDeviceData> DeviceDefinitions { get; set; } = LogitechDeviceDefinitions.Default;

    /// <summary>
    /// Gets or sets the definitions of the wireless devices connected through a Lightspeed receiver.
    /// </summary>
    /// <remarks>
    /// Their product id is the one the receiver reports for them.
    /// </remarks>
    public HidDeviceDefinitions<LogitechDeviceData> WirelessDeviceDefinitions { get; set; } = LogitechDeviceDefinitions.Wireless;

    /// <summary>
    /// Gets or sets the product ids of the Lightspeed receivers that are asked for their wireless devices.
    /// </summary>
    /// <remarks>
    /// A receiver can be part of the <see cref="DeviceDefinitions"/> as well, as the device it comes with.
    /// If that is a keyboard, it is not loaded while the receiver only reports other devices that are part of the <see cref="WirelessDeviceDefinitions"/>.
    /// </remarks>
    public ImmutableArray<int> ReceiverProductIds { get; set; } = LogitechDeviceDefinitions.Receivers;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        AddProblems(problems, DeviceDefinitions, nameof(DeviceDefinitions));
        AddProblems(problems, WirelessDeviceDefinitions, nameof(WirelessDeviceDefinitions));
        if (ReceiverProductIds.IsDefault) problems.Add(new OptionsProblem(null, nameof(ReceiverProductIds), $"{nameof(ReceiverProductIds)} cannot be default."));
    }

    private static void AddProblems(ICollection<OptionsProblem> problems, HidDeviceDefinitions<LogitechDeviceData> definitions, string name)
    {
        if (definitions == null)
        {
            problems.Add(new OptionsProblem(null, name, $"{name} cannot be null."));
            return;
        }

        foreach (HidDeviceDefinition<LogitechDeviceData> definition in definitions)
            if (GetError(definition.ProviderData) is { } error)
                problems.Add(new OptionsProblem(null, name, $"The device {definition.VendorId:X4}:{definition.ProductId:X4} in {name} {error}."));
    }

    /// <summary>
    /// Gets what is wrong with the specified data.
    /// </summary>
    /// <param name="data">The data to check.</param>
    /// <returns>The error, <c>null</c> if the data is valid.</returns>
    internal static string? GetError(LogitechDeviceData? data)
        => data switch
        {
            null => $"has no {nameof(LogitechDeviceData)}",
            LogitechPerKeyData { LedMapping: null } or LogitechZoneData { LedMapping: null } or LogitechPerDeviceData { LedMapping: null } => "has no led mapping",
            LogitechZoneData { Zones: < 1 } => "needs at least one zone",
            LogitechZoneData { ZoneOffset: < 0 } => "cannot start at a negative zone",
            LogitechZoneData zone when zone.GetLedIds().Count() != zone.Zones => "has zones without a led",
            LogitechPerDeviceData { LedMapping.Count: not 1 } => "needs exactly one led",
            LogitechPerKeyData or LogitechZoneData or LogitechPerDeviceData => null,
            _ => $"has the unsupported data '{data.GetType().Name}'"
        };

    #endregion
}
