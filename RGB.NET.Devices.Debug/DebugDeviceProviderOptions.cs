using RGB.NET.Core;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="DebugDeviceProvider"/>.
/// </summary>
public sealed class DebugDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Constants

    internal const string DEFAULT_NAME = "Debug";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the name of the provider.
    /// </summary>
    /// <remarks>
    /// It is the provider part of the ids of the devices.
    /// Give every provider its own name if several are added to one surface, so their devices cannot get the same id.
    /// </remarks>
    public string Name { get; set; } = DEFAULT_NAME;

    /// <summary>
    /// Gets or sets a bool indicating whether the writes to the devices are recorded.
    /// </summary>
    /// <remarks>
    /// They can be read with <see cref="DebugDeviceProvider.GetWrites"/>.
    /// Off by default, since every recorded write allocates.
    /// </remarks>
    public bool RecordWrites { get; set; }

    /// <summary>
    /// Gets or sets a bool indicating whether the provider can hand the control over its devices to another application.
    /// </summary>
    public bool SupportsControlHandoff { get; set; }

    #endregion
}
