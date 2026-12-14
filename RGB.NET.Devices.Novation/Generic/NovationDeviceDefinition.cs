using System;
using System.Collections.Immutable;

namespace RGB.NET.Devices.Novation;

/// <summary>
/// Represents a supported Novation device.
/// </summary>
/// <param name="Device">The device.</param>
/// <param name="PortName">The part of the MIDI port name the device is found by.</param>
/// <param name="Model">The model of the device.</param>
/// <param name="ColorCapabilities">The colors the device can show.</param>
/// <param name="Layout">The LEDs of the device.</param>
internal sealed record NovationDeviceDefinition(NovationDevices Device, string PortName, string Model, NovationColorCapabilities ColorCapabilities, LaunchpadLayout Layout)
{
    #region Constants

    // The first one whose name is part of the port name is used, so the order matters
    internal static readonly ImmutableArray<NovationDeviceDefinition> DEFINITIONS =
    [
        new(NovationDevices.LaunchpadS, "Launchpad S", "Launchpad S", NovationColorCapabilities.LimitedRG, LaunchpadIdMapping.LEGACY),
        new(NovationDevices.LaunchpadMini, "Launchpad Mini", "Launchpad Mini", NovationColorCapabilities.LimitedRG, LaunchpadIdMapping.LEGACY),
        new(NovationDevices.LaunchpadMK2, "Launchpad MK2", "Launchpad MK2", NovationColorCapabilities.RGB, LaunchpadIdMapping.CURRENT),
        new(NovationDevices.LaunchpadPro, "Launchpad Pro", "Launchpad Pro", NovationColorCapabilities.RGB, LaunchpadIdMapping.PRO),
        new(NovationDevices.LaunchpadCustomFirmware, "Launchpad Open", "Launchpad Open", NovationColorCapabilities.RGB, LaunchpadIdMapping.PRO),
        new(NovationDevices.LaunchpadMiniMK3, "LPMiniMK3", "Launchpad Mini MK3", NovationColorCapabilities.RGB, LaunchpadIdMapping.CURRENT),
    ];

    #endregion

    #region Methods

    /// <summary>
    /// Finds the definition of the device with the specified MIDI port.
    /// </summary>
    /// <param name="portName">The name of the MIDI port.</param>
    /// <returns>The definition, <c>null</c> if the device is not supported.</returns>
    internal static NovationDeviceDefinition? Find(string portName)
    {
        foreach (NovationDeviceDefinition definition in DEFINITIONS)
            if (portName.Contains(definition.PortName, StringComparison.OrdinalIgnoreCase))
                return definition;

        return null;
    }

    #endregion
}
