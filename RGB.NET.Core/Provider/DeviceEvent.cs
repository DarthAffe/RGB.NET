using System.Collections.Immutable;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a change reported by a <see cref="IDeviceWatcher{TDescriptor}"/>.
/// </summary>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public abstract record DeviceEvent<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Constructors

    private DeviceEvent() { }

    #endregion

    #region Types

    /// <inheritdoc />
    /// <summary>
    /// Represents a device that was found.
    /// </summary>
    /// <param name="Descriptor">The description of the device.</param>
    public sealed record Arrived(TDescriptor Descriptor) : DeviceEvent<TDescriptor>;

    /// <inheritdoc />
    /// <summary>
    /// Represents a device that is gone.
    /// </summary>
    /// <param name="Id">The id of the device.</param>
    public sealed record Departed(DeviceId Id) : DeviceEvent<TDescriptor>;

    /// <inheritdoc />
    /// <summary>
    /// Represents the full list of present devices.
    /// </summary>
    /// <remarks>
    /// Known devices that are missing in it are gone.
    /// </remarks>
    /// <param name="Present">The descriptions of all present devices.</param>
    public sealed record Snapshot(ImmutableArray<TDescriptor> Present) : DeviceEvent<TDescriptor>;

    #endregion
}
