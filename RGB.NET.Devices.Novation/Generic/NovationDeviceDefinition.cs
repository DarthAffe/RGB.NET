using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace RGB.NET.Devices.Novation;

/// <summary>
/// Represents a supported Novation device.
/// </summary>
/// <param name="Device">The device.</param>
/// <param name="PortName">The pattern of the name of the MIDI port taking the colors. A device has only one, even if it has more ports.</param>
/// <param name="Model">The model of the device.</param>
/// <param name="ColorCapabilities">The colors the device can show.</param>
/// <param name="Layout">The LEDs of the device.</param>
internal sealed record NovationDeviceDefinition(NovationDevices Device, Regex PortName, string Model, NovationColorCapabilities ColorCapabilities, LaunchpadLayout Layout)
{
    #region Constants

    private const RegexOptions OPTIONS = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Standalone mode with the programmer layout, and back to the note layout
    private static readonly ImmutableArray<byte[]> PRO_START = [[0xF0, 0x00, 0x20, 0x29, 0x02, 0x10, 0x21, 0x01, 0xF7], [0xF0, 0x00, 0x20, 0x29, 0x02, 0x10, 0x2C, 0x03, 0xF7]];
    private static readonly ImmutableArray<byte[]> PRO_STOP = [[0xF0, 0x00, 0x20, 0x29, 0x02, 0x10, 0x2C, 0x00, 0xF7]];

    // Programmer mode, and back to the live mode
    private static readonly ImmutableArray<byte[]> MINI_MK3_START = [[0xF0, 0x00, 0x20, 0x29, 0x02, 0x0D, 0x0E, 0x01, 0xF7]];
    private static readonly ImmutableArray<byte[]> MINI_MK3_STOP = [[0xF0, 0x00, 0x20, 0x29, 0x02, 0x0D, 0x0E, 0x00, 0xF7]];

    // Windows numbers the ports of a device, like "MIDIOUT2 (Launchpad Pro)", or uses the names the device has for them, like "Launchpad Pro Standalone Port"
    internal static readonly ImmutableArray<NovationDeviceDefinition> DEFINITIONS =
    [
        new(NovationDevices.LaunchpadS, new Regex("Launchpad S", OPTIONS), "Launchpad S", NovationColorCapabilities.LimitedRG, LaunchpadIdMapping.LEGACY),
        new(NovationDevices.LaunchpadMini, new Regex("Launchpad Mini", OPTIONS), "Launchpad Mini", NovationColorCapabilities.LimitedRG, LaunchpadIdMapping.LEGACY),
        new(NovationDevices.LaunchpadMK2, new Regex("Launchpad MK2", OPTIONS), "Launchpad MK2", NovationColorCapabilities.RGB, LaunchpadIdMapping.MK2),
        new(NovationDevices.LaunchpadPro, new Regex(@"^MIDIOUT2 \(.*Launchpad Pro|Launchpad Pro.* Standalone", OPTIONS), "Launchpad Pro", NovationColorCapabilities.RGB, LaunchpadIdMapping.PRO) { StartMessages = PRO_START, StopMessages = PRO_STOP },
        new(NovationDevices.LaunchpadCustomFirmware, new Regex(@"^(\d+ ?- )?Launchpad Open$|Launchpad Open.* Standalone", OPTIONS), "Launchpad Open", NovationColorCapabilities.RGB, LaunchpadIdMapping.PRO) { StartMessages = PRO_START, StopMessages = PRO_STOP },
        new(NovationDevices.LaunchpadMiniMK3, new Regex(@"^MIDIOUT2 \(.*LPMiniMK3|LPMiniMK3.* MIDI (In|Out)", OPTIONS), "Launchpad Mini MK3", NovationColorCapabilities.RGB, LaunchpadIdMapping.MINI_MK3) { StartMessages = MINI_MK3_START, StopMessages = MINI_MK3_STOP },
    ];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the system exclusive messages that make the device show the colors sent to it.
    /// </summary>
    public ImmutableArray<byte[]> StartMessages { get; init; } = [];

    /// <summary>
    /// Gets the system exclusive messages that return the device to its normal operation.
    /// </summary>
    public ImmutableArray<byte[]> StopMessages { get; init; } = [];

    #endregion

    #region Methods

    /// <summary>
    /// Finds the definition of the device taking its colors on the specified MIDI port.
    /// </summary>
    /// <param name="portName">The name of the MIDI port.</param>
    /// <returns>The definition, <c>null</c> if the device is not supported or takes them on another port.</returns>
    internal static NovationDeviceDefinition? Find(string portName)
    {
        foreach (NovationDeviceDefinition definition in DEFINITIONS)
            if (definition.PortName.IsMatch(portName))
                return definition;

        return null;
    }

    #endregion
}
