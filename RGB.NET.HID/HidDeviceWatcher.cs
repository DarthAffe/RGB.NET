using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID;

/// <summary>
/// Represents a watcher for the connected HID-devices matching a set of <see cref="HidDeviceDefinitions{TData}"/>.
/// It reports a snapshot of all matching devices whenever the device list of the system changes.
/// </summary>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
/// <typeparam name="TData">The type of the provider-specific data of the definitions.</typeparam>
public sealed class HidDeviceWatcher<TDescriptor, TData> : IDeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Constants

    private static readonly TimeSpan DEFAULT_DEBOUNCE = TimeSpan.FromMilliseconds(500);

    #endregion

    #region Properties & Fields

    private readonly IHidDeviceList _deviceList;
    private readonly HidDeviceDefinitions<TData> _definitions;
    private readonly Func<HidDevice, HidDeviceDefinition<TData>, IEnumerable<TDescriptor>> _describe;
    private readonly TimeSpan _debounce;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _disposeCts = new();

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HidDeviceWatcher{TDescriptor,TData}"/> class.
    /// </summary>
    /// <param name="definitions">The definitions of the devices to report.</param>
    /// <param name="describe">
    /// The function describing a connected device matching a definition. It can return no descriptor to skip the device, or more than one for devices with multiple channels.
    /// A device is usually connected with more than one HID-interface, descriptors with an id that's already reported are ignored.
    /// If it throws the device is skipped until the device list changes again.
    /// </param>
    /// <param name="debounce">The time the device list has to stay unchanged before a new snapshot is reported. If <c>null</c> 500ms are used.</param>
    /// <param name="timeProvider">The time provider used for the debounce. If <c>null</c> <see cref="TimeProvider.System"/> is used.</param>
    /// <param name="logger">The logger used to report devices that can't be described.</param>
    public HidDeviceWatcher(HidDeviceDefinitions<TData> definitions, Func<HidDevice, HidDeviceDefinition<TData>, IEnumerable<TDescriptor>> describe,
                            TimeSpan? debounce = null, TimeProvider? timeProvider = null, ILogger? logger = null)
        : this(LocalHidDeviceList.Instance, definitions, describe, debounce, timeProvider, logger)
    { }

    internal HidDeviceWatcher(IHidDeviceList deviceList, HidDeviceDefinitions<TData> definitions, Func<HidDevice, HidDeviceDefinition<TData>, IEnumerable<TDescriptor>> describe,
                              TimeSpan? debounce = null, TimeProvider? timeProvider = null, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(deviceList);
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(describe);
        if (debounce != null)
            ArgumentOutOfRangeException.ThrowIfLessThan(debounce.Value, TimeSpan.Zero, nameof(debounce));

        this._deviceList = deviceList;
        this._definitions = definitions;
        this._describe = describe;
        this._debounce = debounce ?? DEFAULT_DEBOUNCE;
        this._timeProvider = timeProvider ?? TimeProvider.System;
        this._logger = logger ?? NullLogger.Instance;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposeCts.IsCancellationRequested, this);

        return WatchCoreAsync(cancellationToken);
    }

    private async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);

        Channel<bool> changed = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        EventHandler onChanged = (_, _) => changed.Writer.TryWrite(true);

        // subscribed before the enumeration, so nothing changing while it runs is lost
        _deviceList.Changed += onChanged;
        try
        {
            yield return CreateSnapshot();

            while (true)
            {
                await changed.Reader.ReadAsync(cts.Token).ConfigureAwait(false);

                // plugging in a device changes the list multiple times, so wait until it's quiet
                do await Task.Delay(_debounce, _timeProvider, cts.Token).ConfigureAwait(false);
                while (changed.Reader.TryRead(out _));

                yield return CreateSnapshot();
            }
        }
        finally
        {
            _deviceList.Changed -= onChanged;
        }
    }

    private DeviceEvent<TDescriptor>.Snapshot CreateSnapshot()
    {
        ImmutableArray<TDescriptor>.Builder present = ImmutableArray.CreateBuilder<TDescriptor>();
        HashSet<DeviceId> ids = [];

        foreach (HidDevice device in _deviceList.GetHidDevices())
        {
            if (!_definitions.TryGet(device.VendorID, device.ProductID, out HidDeviceDefinition<TData>? definition)) continue;

            TDescriptor[] descriptors;
            try
            {
                descriptors = [.. _describe(device, definition)];
            }
            catch (Exception ex)
            {
                _logger.HidDeviceDescribeFailed(ex, definition.Model, device.DevicePath);
                continue;
            }

            foreach (TDescriptor descriptor in descriptors)
                if (ids.Add(descriptor.Id))
                    present.Add(descriptor);
        }

        return new DeviceEvent<TDescriptor>.Snapshot(present.DrainToImmutable());
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _disposeCts.Cancel();
        return ValueTask.CompletedTask;
    }

    #endregion
}
