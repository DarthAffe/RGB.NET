using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID;

/// <inheritdoc />
/// <summary>
/// Represents a watcher for the connected HID-devices matching a set of <see cref="HidDeviceDefinitions{TData}"/>.
/// </summary>
/// <remarks>
/// It reports a snapshot of all matching devices whenever the device list of the system changes.
/// With a <see cref="HidDeviceDetection{TData}"/> devices of known vendors that are not defined are detected as well.
/// Defined devices are reported first, so they win if a detected device gets the same id.
/// A device is described once while it stays connected, it is described again after it was plugged out or when the watcher is watched again.
/// Devices that could not be described or detected are tried again after <see cref="HidDeviceWatcherOptions{TData}.DescribeRetryInterval"/>, their failure is logged once.
/// While they keep failing every retry waits twice as long as the one before, up to five minutes, until the device list changes.
/// Virtual HID-devices created by software, like the Dynamic Lighting devices vendor tools create through the Windows Virtual HID Framework, are never reported.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
/// <typeparam name="TData">The type of the provider-specific data of the definitions.</typeparam>
public sealed class HidDeviceWatcher<TDescriptor, TData> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Constants

    private static readonly TimeSpan MAX_RETRY_DELAY = TimeSpan.FromMinutes(5);

    #endregion

    #region Properties & Fields

    private readonly IHidDeviceList _deviceList;
    private readonly HidDeviceDefinitions<TData> _definitions;
    private readonly Func<HidDevice, HidDeviceDefinition<TData>, IEnumerable<TDescriptor>> _describe;
    private readonly HidDeviceDetection<TData>? _detection;
    private readonly FrozenSet<int> _undefinedVendorIds;

    private readonly TimeSpan _debounce;
    private readonly TimeSpan _retryInterval;
    private readonly TimeProvider _timeProvider;

    private readonly ILogger _logger;

    // Detected once per vendor and product id, since reading a LampArray opens the device, only final answers are kept
    private readonly Lock _detectedLock = new();
    private readonly Dictionary<(int VendorId, int ProductId), HidDeviceDefinition<TData>?> _detected = [];
    private readonly HashSet<(int VendorId, int ProductId)> _loggedUndefined = [];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HidDeviceWatcher{TDescriptor,TData}"/> class.
    /// </summary>
    /// <param name="definitions">The definitions of the devices to report.</param>
    /// <param name="describe">
    /// The function describing a connected device matching a definition. It can return no descriptor to skip the device, or more than one for devices with multiple channels.
    /// A device is usually connected with more than one HID-interface, descriptors with an id that is already reported are ignored.
    /// It is called once per HID-interface while it stays connected and keeps its definition, its descriptors are reused for the following snapshots.
    /// If it throws the device is skipped and tried again after <see cref="HidDeviceWatcherOptions{TData}.DescribeRetryInterval"/> or the next change of the device list.
    /// </param>
    /// <param name="options">The options of the watcher. If <c>null</c> the defaults are used.</param>
    public HidDeviceWatcher(HidDeviceDefinitions<TData> definitions, Func<HidDevice, HidDeviceDefinition<TData>, IEnumerable<TDescriptor>> describe,
                            HidDeviceWatcherOptions<TData>? options = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(describe);

        options ??= new HidDeviceWatcherOptions<TData>();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Debounce, TimeSpan.Zero, nameof(options.Debounce));
        if ((options.DescribeRetryInterval <= TimeSpan.Zero) && (options.DescribeRetryInterval != Timeout.InfiniteTimeSpan))
            throw new ArgumentOutOfRangeException(nameof(options), options.DescribeRetryInterval, "The describe retry interval needs to be positive or infinite.");
        ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options.TimeProvider));
        ArgumentNullException.ThrowIfNull(options.Logger, nameof(options.Logger));
        ArgumentNullException.ThrowIfNull(options.UndefinedVendorIds, nameof(options.UndefinedVendorIds));

        this._deviceList = options.DeviceList ?? HidDeviceLists.Current;
        this._definitions = definitions;
        this._describe = describe;
        this._detection = options.Detection;
        this._undefinedVendorIds = options.UndefinedVendorIds.ToFrozenSet();
        this._debounce = options.Debounce;
        this._retryInterval = options.DescribeRetryInterval;
        this._timeProvider = options.TimeProvider;
        this._logger = options.Logger;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Channel<bool> changed = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        EventHandler onChanged = (_, _) => changed.Writer.TryWrite(true);

        // Describing usually opens the device, so it is done once per enumeration
        DescribedDevices described = new();

        // Subscribed before the enumeration, so nothing changing meanwhile is lost
        _deviceList.Changed += onChanged;
        try
        {
            yield return CreateSnapshot(described);

            // The retries since the last change, every one waits twice as long, since a failure that stays rarely goes away on its own
            int retries = 0;
            while (true)
            {
                // Devices that failed are tried again after the interval, if nothing changes before
                TimeSpan retryDelay = described.HasFailures ? GetRetryDelay(retries) : Timeout.InfiniteTimeSpan;
                if (!await WaitForChangeAsync(changed.Reader, retryDelay, cancellationToken).ConfigureAwait(false))
                {
                    retries++;
                    yield return CreateSnapshot(described);
                    continue;
                }

                retries = 0;

                // Plugging in a device changes the list multiple times, so wait until it is quiet
                do await Task.Delay(_debounce, _timeProvider, cancellationToken).ConfigureAwait(false);
                while (changed.Reader.TryRead(out _));

                yield return CreateSnapshot(described);
            }
        }
        finally
        {
            _deviceList.Changed -= onChanged;
        }
    }

    /// <summary>
    /// Waits for the next change of the device list.
    /// </summary>
    /// <param name="changed">The channel signaling the changes.</param>
    /// <param name="retryDelay">The time after which the failed devices are tried again; <see cref="Timeout.InfiniteTimeSpan"/> to only wait for a change.</param>
    /// <param name="cancellationToken">The token to stop waiting.</param>
    /// <returns><c>true</c> if the device list changed; <c>false</c> if the retry delay passed before.</returns>
    private async ValueTask<bool> WaitForChangeAsync(ChannelReader<bool> changed, TimeSpan retryDelay, CancellationToken cancellationToken)
    {
        if (retryDelay == Timeout.InfiniteTimeSpan)
        {
            await changed.ReadAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }

        using CancellationTokenSource retryTimeout = new(retryDelay, _timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, retryTimeout.Token);
        try
        {
            await changed.ReadAsync(linked.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (retryTimeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>
    /// Gets the time to wait before the failed devices are tried again.
    /// </summary>
    /// <param name="retries">The number of retries since the last change of the device list.</param>
    /// <returns>The retry interval doubled for every retry, at most <see cref="MAX_RETRY_DELAY"/> or the retry interval if that is longer.</returns>
    private TimeSpan GetRetryDelay(int retries)
    {
        if (_retryInterval == Timeout.InfiniteTimeSpan) return Timeout.InfiniteTimeSpan;

        TimeSpan max = _retryInterval > MAX_RETRY_DELAY ? _retryInterval : MAX_RETRY_DELAY;
        TimeSpan delay = _retryInterval;
        for (int i = 0; (i < retries) && (delay < max); i++)
            delay *= 2;

        return delay < max ? delay : max;
    }

    private DeviceEvent<TDescriptor>.Snapshot CreateSnapshot(DescribedDevices described)
    {
        ImmutableArray<TDescriptor>.Builder present = ImmutableArray.CreateBuilder<TDescriptor>();
        HashSet<DeviceId> ids = [];
        Dictionary<(int, int), List<HidDevice>>? unknown = null;

        foreach (HidDevice device in _deviceList.GetHidDevices())
        {
            if (IsVirtual(device)) continue;

            described.Seen(device.DevicePath);
            if (_definitions.TryGet(device.VendorID, device.ProductID, out HidDeviceDefinition<TData>? definition))
                Describe(device, definition, described, present, ids);
            else if ((_detection != null) && _detection.VendorIds.Contains(device.VendorID))
            {
                unknown ??= [];
                if (!unknown.TryGetValue((device.VendorID, device.ProductID), out List<HidDevice>? interfaces))
                    unknown.Add((device.VendorID, device.ProductID), interfaces = []);

                interfaces.Add(device);
            }
            else if (_undefinedVendorIds.Contains(device.VendorID))
                LogUndefined(device);
        }

        // After the defined devices, so they win if a detected device gets the same id
        if (unknown != null)
            foreach (List<HidDevice> interfaces in unknown.Values)
                if (GetDetectedDefinition(interfaces, described) is { } definition)
                    foreach (HidDevice device in interfaces)
                        Describe(device, definition, described, present, ids);

        described.Complete();

        return new DeviceEvent<TDescriptor>.Snapshot(present.DrainToImmutable());
    }

    private void Describe(HidDevice device, HidDeviceDefinition<TData> definition, DescribedDevices described, ImmutableArray<TDescriptor>.Builder present, HashSet<DeviceId> ids)
    {
        if (!described.TryGet(device.DevicePath, definition, out TDescriptor[]? descriptors))
        {
            try
            {
                descriptors = [.. _describe(device, definition)];
            }
            catch (Exception ex)
            {
                if (described.Fail((device.DevicePath, 0, 0)))
                    _logger.HidDeviceDescribeFailed(ex, definition.Model, device.DevicePath);
                return;
            }

            described.Add(device.DevicePath, definition, descriptors);
        }

        foreach (TDescriptor descriptor in descriptors)
            if (ids.Add(descriptor.Id))
                present.Add(descriptor);
    }

    private void LogUndefined(HidDevice device)
    {
        lock (_detectedLock)
            if (!_loggedUndefined.Add((device.VendorID, device.ProductID)))
                return;

        if (_logger.IsEnabled(LogLevel.Information))
            _logger.HidDeviceUndefined(device.VendorID, device.ProductID, GetProductName([device]));
    }

    private HidDeviceDefinition<TData>? GetDetectedDefinition(List<HidDevice> interfaces, DescribedDevices described)
    {
        (int vendorId, int productId) = (interfaces[0].VendorID, interfaces[0].ProductID);
        lock (_detectedLock)
            if (_detected.TryGetValue((vendorId, productId), out HidDeviceDefinition<TData>? known))
                return known;

        // While it keeps failing, it is only logged the first time
        (string?, int, int) key = (null, vendorId, productId);
        bool log = !described.HasFailed(key);

        HidDeviceDefinition<TData>? definition;
        bool isFinal;
        try
        {
            definition = Detect(_detection!, interfaces, log, out isFinal);
        }
        catch (Exception ex)
        {
            if (described.Fail(key))
                _logger.HidDeviceDetectFailed(ex, vendorId, productId);
            return null;
        }

        // A failed LampArray read is tried again, the product id only stands in until then
        if (isFinal)
            lock (_detectedLock)
                _detected[(vendorId, productId)] = definition;
        else
            described.Fail(key);

        return definition;
    }

    private HidDeviceDefinition<TData>? Detect(HidDeviceDetection<TData> detection, List<HidDevice> interfaces, bool log, out bool isFinal)
    {
        HidDevice first = interfaces[0];
        string? productName = GetProductName(interfaces);
        isFinal = true;

        if (detection.UsesLampArray)
            foreach (HidDevice device in interfaces)
            {
                if (!HidLampArray.HasLampArray(device)) continue;

                HidLampArrayAttributes? attributes = TryReadLampArray(device, log);
                if ((attributes is { } read) && (detection.FromLampArray!(new HidUnknownDevice(device, productName), read) is { } fromLampArray))
                {
                    _logger.HidDeviceDetected(first.VendorID, first.ProductID, productName, HidDetectionModes.LampArray, fromLampArray.DeviceType, fromLampArray.Model);
                    return fromLampArray;
                }

                isFinal = attributes.HasValue;
                break;
            }

        if (detection.UsesProductId && (detection.FromProductId!(new HidUnknownDevice(first, productName)) is { } fromProductId))
        {
            if (isFinal || log)
                _logger.HidDeviceDetected(first.VendorID, first.ProductID, productName, HidDetectionModes.ProductId, fromProductId.DeviceType, fromProductId.Model);
            return fromProductId;
        }

        if (isFinal || log)
            _logger.HidDeviceNotDetected(first.VendorID, first.ProductID, productName);
        return null;
    }

    private HidLampArrayAttributes? TryReadLampArray(HidDevice device, bool log)
    {
        try
        {
            return HidLampArray.ReadAttributes(device);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            if (log)
                _logger.HidLampArrayReadFailed(ex, device.VendorID, device.ProductID, device.DevicePath);
            return null;
        }
    }

    /// <summary>
    /// Checks whether the specified HID-interface was created by software through the Windows Virtual HID Framework.
    /// </summary>
    /// <remarks>
    /// Vendor tools use it to offer their devices to Dynamic Lighting. They take the vendor id, but not the product id of the hardware, so they cannot be matched to it.
    /// </remarks>
    /// <param name="device">The HID-interface to check.</param>
    /// <returns><c>true</c> if the interface is virtual; otherwise, <c>false</c>.</returns>
    internal static bool IsVirtual(HidDevice device) => device.DevicePath.Contains("hid_device_system_vhf", StringComparison.OrdinalIgnoreCase);

    private static string? GetProductName(List<HidDevice> interfaces)
    {
        foreach (HidDevice device in interfaces)
        {
            try
            {
                string name = device.GetProductName();
                if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            }
            // Some interfaces do not answer, like while the system holds them
            catch (IOException) { }
        }

        return null;
    }

    #endregion

    /// <summary>
    /// Holds the descriptors of the HID-interfaces described in one enumeration, by their device path, and what failed in the last snapshot.
    /// </summary>
    private sealed class DescribedDevices
    {
        #region Properties & Fields

        private readonly Dictionary<string, (HidDeviceDefinition<TData> Definition, TDescriptor[] Descriptors)> _descriptors = [];
        private readonly HashSet<string> _seen = [];

        // A failed describe by its device path, a failed detection by its vendor and product id
        private HashSet<(string? DevicePath, int VendorId, int ProductId)> _failed = [];
        private HashSet<(string? DevicePath, int VendorId, int ProductId)> _failing = [];

        /// <summary>
        /// Gets a bool indicating whether something failed in the last snapshot.
        /// </summary>
        internal bool HasFailures => _failed.Count > 0;

        #endregion

        #region Methods

        internal void Seen(string devicePath) => _seen.Add(devicePath);

        /// <summary>
        /// Marks the specified describe or detection as failed in this snapshot.
        /// </summary>
        /// <returns><c>true</c> if it did not fail in the last snapshot and is logged; otherwise, <c>false</c>.</returns>
        internal bool Fail((string? DevicePath, int VendorId, int ProductId) key)
        {
            _failing.Add(key);
            return !_failed.Contains(key);
        }

        internal bool HasFailed((string? DevicePath, int VendorId, int ProductId) key) => _failed.Contains(key);

        internal bool TryGet(string devicePath, HidDeviceDefinition<TData> definition, [NotNullWhen(true)] out TDescriptor[]? descriptors)
        {
            if (_descriptors.TryGetValue(devicePath, out (HidDeviceDefinition<TData> Definition, TDescriptor[] Descriptors) described) && described.Definition.Equals(definition))
            {
                descriptors = described.Descriptors;
                return true;
            }

            descriptors = null;
            return false;
        }

        internal void Add(string devicePath, HidDeviceDefinition<TData> definition, TDescriptor[] descriptors) => _descriptors[devicePath] = (definition, descriptors);

        /// <summary>
        /// Removes the interfaces that were not part of the snapshot and keeps what failed in it.
        /// </summary>
        /// <remarks>
        /// They are described again once they are back.
        /// </remarks>
        internal void Complete()
        {
            foreach (string devicePath in _descriptors.Keys)
                if (!_seen.Contains(devicePath))
                    _descriptors.Remove(devicePath);

            _seen.Clear();

            (_failed, _failing) = (_failing, _failed);
            _failing.Clear();
        }

        #endregion
    }
}
