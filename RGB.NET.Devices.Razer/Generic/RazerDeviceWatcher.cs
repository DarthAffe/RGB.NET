using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc />
/// <summary>
/// Represents a watcher adding the emulator devices to the snapshots of the HID-watcher.
/// </summary>
/// <remarks>
/// They are added for every endpoint no device was found for.
/// </remarks>
internal sealed class RazerDeviceWatcher : DeviceWatcher<RazerDeviceDescriptor>
{
    #region Properties & Fields

    private readonly IDeviceWatcher<RazerDeviceDescriptor> _hidWatcher;
    private readonly ImmutableArray<RazerDeviceDescriptor> _emulatorDevices;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RazerDeviceWatcher"/> class.
    /// </summary>
    /// <param name="hidWatcher">The watcher reporting the connected devices. It is disposed with this watcher.</param>
    /// <param name="emulatorDevices">The devices reported if their endpoint has no connected device.</param>
    internal RazerDeviceWatcher(IDeviceWatcher<RazerDeviceDescriptor> hidWatcher, ImmutableArray<RazerDeviceDescriptor> emulatorDevices)
    {
        this._hidWatcher = hidWatcher;
        this._emulatorDevices = emulatorDevices;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<RazerDeviceDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (DeviceEvent<RazerDeviceDescriptor> deviceEvent in _hidWatcher.WatchAsync(cancellationToken).ConfigureAwait(false))
            yield return deviceEvent is DeviceEvent<RazerDeviceDescriptor>.Snapshot snapshot ? AddEmulatorDevices(snapshot) : deviceEvent;
    }

    private DeviceEvent<RazerDeviceDescriptor>.Snapshot AddEmulatorDevices(DeviceEvent<RazerDeviceDescriptor>.Snapshot snapshot)
    {
        HashSet<DeviceId> ids = [];
        foreach (RazerDeviceDescriptor descriptor in snapshot.Present)
            ids.Add(descriptor.Id);

        ImmutableArray<RazerDeviceDescriptor>.Builder present = ImmutableArray.CreateBuilder<RazerDeviceDescriptor>();
        present.AddRange(snapshot.Present);
        foreach (RazerDeviceDescriptor descriptor in _emulatorDevices)
            if (!ids.Contains(descriptor.Id))
                present.Add(descriptor);

        return new DeviceEvent<RazerDeviceDescriptor>.Snapshot(present.DrainToImmutable());
    }

    /// <inheritdoc />
    protected override ValueTask OnDisposedAsync() => _hidWatcher.DisposeAsync();

    #endregion
}
