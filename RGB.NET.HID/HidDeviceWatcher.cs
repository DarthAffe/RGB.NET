using System;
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
using Microsoft.Extensions.Logging.Abstractions;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID;

/// <inheritdoc />
/// <summary>
/// Represents a watcher for the connected HID-devices matching a set of <see cref="HidDeviceDefinitions{TData}"/>.
/// It reports a snapshot of all matching devices whenever the device list of the system changes.
/// </summary>
/// <remarks>
/// With a <see cref="HidDeviceDetection{TData}"/> devices of known vendors that aren't defined are detected as well.
/// Defined devices are reported first, so they win if a detected device gets the same id.
/// A device is described once while it stays connected, it's described again after it was plugged out or when the watcher is watched again.
/// Virtual HID-devices created by software, like the Dynamic Lighting devices vendor tools create through the Windows Virtual HID Framework, are never reported.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
/// <typeparam name="TData">The type of the provider-specific data of the definitions.</typeparam>
public sealed class HidDeviceWatcher<TDescriptor, TData> : DeviceWatcher<TDescriptor>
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
    private readonly HidDeviceDetection<TData>? _detection;

    // detected once per vendor and product id, since reading a LampArray opens the device. Only final answers are kept.
    private readonly Lock _detectedLock = new();
    private readonly Dictionary<(int VendorId, int ProductId), HidDeviceDefinition<TData>?> _detected = [];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HidDeviceWatcher{TDescriptor,TData}"/> class.
    /// </summary>
    /// <param name="definitions">The definitions of the devices to report.</param>
    /// <param name="describe">
    /// The function describing a connected device matching a definition. It can return no descriptor to skip the device, or more than one for devices with multiple channels.
    /// A device is usually connected with more than one HID-interface, descriptors with an id that's already reported are ignored.
    /// It's called once per HID-interface while it stays connected and keeps its definition, its descriptors are reused for the following snapshots.
    /// If it throws the device is skipped until the device list changes again.
    /// </param>
    /// <param name="debounce">The time the device list has to stay unchanged before a new snapshot is reported. If <c>null</c> 500ms are used.</param>
    /// <param name="timeProvider">The time provider used for the debounce. If <c>null</c> <see cref="TimeProvider.System"/> is used.</param>
    /// <param name="logger">The logger used to report devices that can't be described and the detected devices.</param>
    /// <param name="detection">The detection of devices that aren't defined. If <c>null</c> only defined devices are reported.</param>
    public HidDeviceWatcher(HidDeviceDefinitions<TData> definitions, Func<HidDevice, HidDeviceDefinition<TData>, IEnumerable<TDescriptor>> describe,
                            TimeSpan? debounce = null, TimeProvider? timeProvider = null, ILogger? logger = null, HidDeviceDetection<TData>? detection = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(describe);
        if (debounce != null)
            ArgumentOutOfRangeException.ThrowIfLessThan(debounce.Value, TimeSpan.Zero, nameof(debounce));

        this._deviceList = HidDeviceLists.Current;
        this._definitions = definitions;
        this._describe = describe;
        this._debounce = debounce ?? DEFAULT_DEBOUNCE;
        this._timeProvider = timeProvider ?? TimeProvider.System;
        this._logger = logger ?? NullLogger.Instance;
        this._detection = detection;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Channel<bool> changed = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        EventHandler onChanged = (_, _) => changed.Writer.TryWrite(true);

        // describing usually opens the device, so it's done once per enumeration and a fresh one describes everything again
        DescribedDevices described = new();

        // subscribed before the enumeration, so nothing changing while it runs is lost
        _deviceList.Changed += onChanged;
        try
        {
            yield return CreateSnapshot(described);

            while (true)
            {
                await changed.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);

                // plugging in a device changes the list multiple times, so wait until it's quiet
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

    private DeviceEvent<TDescriptor>.Snapshot CreateSnapshot(DescribedDevices described)
    {
        ImmutableArray<TDescriptor>.Builder present = ImmutableArray.CreateBuilder<TDescriptor>();
        HashSet<DeviceId> ids = [];
        Dictionary<(int, int), List<HidDevice>>? unknown = null;

        foreach (HidDevice device in _deviceList.GetHidDevices())
        {
            if (IsVirtual(device)) continue;

            if (_definitions.TryGet(device.VendorID, device.ProductID, out HidDeviceDefinition<TData>? definition))
                Describe(device, definition, described, present, ids);
            else if ((_detection != null) && _detection.VendorIds.Contains(device.VendorID))
            {
                unknown ??= [];
                if (!unknown.TryGetValue((device.VendorID, device.ProductID), out List<HidDevice>? interfaces))
                    unknown.Add((device.VendorID, device.ProductID), interfaces = []);

                interfaces.Add(device);
            }
        }

        // after the defined devices, so they win if a detected device gets the same id
        if (unknown != null)
            foreach (List<HidDevice> interfaces in unknown.Values)
                if (GetDetectedDefinition(interfaces) is { } definition)
                    foreach (HidDevice device in interfaces)
                        Describe(device, definition, described, present, ids);

        described.RemoveMissing();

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
                _logger.HidDeviceDescribeFailed(ex, definition.Model, device.DevicePath);
                return;
            }

            // failures aren't kept, so the device is tried again on the next change
            described.Add(device.DevicePath, definition, descriptors);
        }

        foreach (TDescriptor descriptor in descriptors)
            if (ids.Add(descriptor.Id))
                present.Add(descriptor);
    }

    private HidDeviceDefinition<TData>? GetDetectedDefinition(List<HidDevice> interfaces)
    {
        (int vendorId, int productId) = (interfaces[0].VendorID, interfaces[0].ProductID);
        lock (_detectedLock)
            if (_detected.TryGetValue((vendorId, productId), out HidDeviceDefinition<TData>? known))
                return known;

        HidDeviceDefinition<TData>? definition;
        bool isFinal;
        try
        {
            definition = Detect(_detection!, interfaces, out isFinal);
        }
        catch (Exception ex)
        {
            _logger.HidDeviceDetectFailed(ex, vendorId, productId);
            return null;
        }

        // a failed LampArray read is tried again on the next change, the product id only stands in until then
        if (isFinal)
            lock (_detectedLock)
                _detected[(vendorId, productId)] = definition;

        return definition;
    }

    private HidDeviceDefinition<TData>? Detect(HidDeviceDetection<TData> detection, List<HidDevice> interfaces, out bool isFinal)
    {
        HidDevice first = interfaces[0];
        string? productName = GetProductName(interfaces);
        isFinal = true;

        if (detection.UsesLampArray)
            foreach (HidDevice device in interfaces)
            {
                if (!HidLampArray.HasLampArray(device)) continue;

                // a device has one LampArray, if it can't be read or doesn't tell enough the product id decides
                HidLampArrayAttributes? attributes = TryReadLampArray(device);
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
            _logger.HidDeviceDetected(first.VendorID, first.ProductID, productName, HidDetectionModes.ProductId, fromProductId.DeviceType, fromProductId.Model);
            return fromProductId;
        }

        _logger.HidDeviceNotDetected(first.VendorID, first.ProductID, productName);
        return null;
    }

    private HidLampArrayAttributes? TryReadLampArray(HidDevice device)
    {
        try
        {
            return HidLampArray.ReadAttributes(device);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.HidLampArrayReadFailed(ex, device.VendorID, device.ProductID, device.DevicePath);
            return null;
        }
    }

    /// <summary>
    /// Checks whether the specified HID-interface was created by software through the Windows Virtual HID Framework.
    /// </summary>
    /// <remarks>
    /// Vendor tools use it to offer their devices to Dynamic Lighting. They take the vendor id, but not the product id of the hardware, so they can't be matched to it.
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
            // some interfaces don't answer, for example while the system holds them
            catch (IOException) { }
        }

        return null;
    }

    #endregion

    /// <summary>
    /// Holds the descriptors of the HID-interfaces described in one enumeration, by their device path.
    /// </summary>
    private sealed class DescribedDevices
    {
        #region Properties & Fields

        private readonly Dictionary<string, (HidDeviceDefinition<TData> Definition, TDescriptor[] Descriptors)> _descriptors = [];
        private readonly HashSet<string> _seen = [];

        #endregion

        #region Methods

        // a device detected differently than before is described again
        internal bool TryGet(string devicePath, HidDeviceDefinition<TData> definition, [NotNullWhen(true)] out TDescriptor[]? descriptors)
        {
            _seen.Add(devicePath);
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
        /// Removes the interfaces that weren't part of the snapshot, so they are described again once they are back.
        /// </summary>
        internal void RemoveMissing()
        {
            foreach (string devicePath in _descriptors.Keys)
                if (!_seen.Contains(devicePath))
                    _descriptors.Remove(devicePath);

            _seen.Clear();
        }

        #endregion
    }
}
