using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Novation-device found by its MIDI output port.
/// </summary>
/// <remarks>
/// MIDI reports no serial numbers. The hardware key is the device interface of the port, like "path:\\?\usb#vid_1235&amp;pid_0069…/0", so a device keeps it as long as it is plugged into the same USB port.
/// If the driver does not report the interface it is the name of the port, like "model:Launchpad S/0".
/// The number is the position among the supported ports with the same key.
/// </remarks>
public sealed record NovationDeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the Novation device.
    /// </summary>
    public NovationDevices NovationDevice { get; }

    /// <summary>
    /// Gets the colors the device can show.
    /// </summary>
    public NovationColorCapabilities ColorCapabilities { get; }

    /// <summary>
    /// Gets the name of the MIDI output port of the device.
    /// </summary>
    public string PortName { get; }

    /// <summary>
    /// Gets the index of the MIDI output port.
    /// </summary>
    /// <remarks>
    /// It changes when other MIDI devices are plugged in or out.
    /// </remarks>
    internal int PortIndex { get; }

    /// <summary>
    /// Gets the definition of the device.
    /// </summary>
    internal NovationDeviceDefinition Definition { get; }

    #endregion

    #region Constructors

    private NovationDeviceDescriptor(string provider, string hardwareKey, NovationDeviceDefinition definition, int portIndex, string portName)
        : base(new DeviceId(provider, hardwareKey), RGBDeviceType.LedMatrix, "Novation", definition.Model)
    {
        this.NovationDevice = definition.Device;
        this.ColorCapabilities = definition.ColorCapabilities;
        this.PortName = portName;
        this.PortIndex = portIndex;
        this.Definition = definition;

        LedSignature = definition.Layout.Signature;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Describes the supported devices of the specified MIDI output ports.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="ports">The MIDI output ports.</param>
    /// <returns>The descriptions in the order of the ports.</returns>
    internal static ImmutableArray<NovationDeviceDescriptor> Describe(string provider, IMidiOutputPorts ports)
    {
        ImmutableArray<NovationDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<NovationDeviceDescriptor>();

        ImmutableArray<string> names = ports.GetNames();
        Dictionary<string, int> ordinals = new(StringComparer.Ordinal);
        for (int index = 0; index < names.Length; index++)
        {
            string name = names[index];
            NovationDeviceDefinition? definition = NovationDeviceDefinition.Find(name);
            if (definition == null) continue;

            string key = DeviceId.RemoveControlCharacters(ports.GetInterfacePath(index) is { } path ? $"path:{path}" : $"model:{name}");
            int ordinal = ordinals.GetValueOrDefault(key);
            ordinals[key] = ordinal + 1;

            descriptors.Add(new NovationDeviceDescriptor(provider, $"{key}/{ordinal}", definition, index, name));
        }

        return descriptors.DrainToImmutable();
    }

    #endregion
}
