using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="RazerDeviceProvider"/>.
/// </summary>
public sealed class RazerDeviceProviderOptions : NativeSdkProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the definitions of the devices the provider looks for.
    /// </summary>
    /// <remarks>
    /// Since the Razer-SDK does not report its devices, only defined devices are found.
    /// </remarks>
    /// <example>
    /// <code>
    /// options.DeviceDefinitions = RazerDeviceDefinitions.Default.With(RazerDeviceDefinitions.Load("my-devices.json"));
    /// options.DeviceDefinitions = RazerDeviceDefinitions.Default.With([new(RazerDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new(LedMappings.Mouse, RazerEndpointType.Mouse))]);
    /// </code>
    /// </example>
    public HidDeviceDefinitions<RazerDeviceData> DeviceDefinitions { get; set; } = RazerDeviceDefinitions.Default;

    /// <summary>
    /// Gets or sets the ways Razer-devices are detected that are not part of the <see cref="DeviceDefinitions"/>.
    /// </summary>
    /// <remarks>
    /// Defined devices always use their definition.
    /// Every detected device is logged with its ids to add it to the definitions.
    /// A LampArray reporting a keyboard, mouse, headset or speaker decides the endpoint. Otherwise the range of the product id does,
    /// which fits most devices but not keypads, speakers and docks, they are driven through the wrong endpoint until they are defined.
    /// </remarks>
    public HidDetectionModes Detection { get; set; } = HidDetectionModes.All;

    /// <summary>
    /// Gets or sets the endpoints that get a device even if no device using them is found.
    /// </summary>
    /// <remarks>
    /// Use it to drive the Chroma emulator.
    /// </remarks>
    public RazerEndpointType LoadEmulatorDevices { get; set; } = RazerEndpointType.None;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (DeviceDefinitions == null)
        {
            problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot be null."));
            return;
        }

        foreach (HidDeviceDefinition<RazerDeviceData> definition in DeviceDefinitions)
        {
            RazerDeviceData? data = definition.ProviderData;
            if ((data == null) || (data.LedMapping == null))
                problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"The device {definition.VendorId:X4}:{definition.ProductId:X4} has no {nameof(RazerDeviceData)} or led mapping."));
            else if (!IsSingleEndpoint(data.Endpoint))
                problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"The device {definition.VendorId:X4}:{definition.ProductId:X4} needs exactly one endpoint, but has '{data.Endpoint}'."));
        }
    }

    internal static bool IsSingleEndpoint(RazerEndpointType endpoint)
        => endpoint is RazerEndpointType.Keyboard or RazerEndpointType.LaptopKeyboard or RazerEndpointType.Mouse or RazerEndpointType.Headset
                    or RazerEndpointType.Mousepad or RazerEndpointType.Keypad or RazerEndpointType.ChromaLink;

    #endregion
}
