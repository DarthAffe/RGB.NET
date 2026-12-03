using RGB.NET.Core;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="DebugDeviceProvider"/>.
/// </summary>
public sealed class DebugProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether the writes to the devices are recorded.
    /// </summary>
    /// <remarks>
    /// They can be read with <see cref="DebugDeviceProvider.GetWrites"/>.
    /// Benchmarks turn this off, since every recorded write allocates.
    /// </remarks>
    public bool RecordWrites { get; set; } = true;

    /// <summary>
    /// Gets or sets a bool indicating whether the provider can hand the control over its devices to another application.
    /// </summary>
    public bool SupportsControlHandoff { get; set; }

    #endregion
}
