using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.TestDevices;

/// <summary>
/// A provider recording every call. By default it connects, watches with a <see cref="ChannelWatcher{TDescriptor}"/> over <see cref="Present"/> and creates <see cref="TestDevice"/>s.
/// </summary>
internal sealed class TestDeviceProvider(RGBDeviceProviderOptions options, ILoggerFactory loggerFactory = null, string name = "Test")
    : RGBDeviceProvider<RGBDeviceProviderOptions, TestDescriptor>(name, options, loggerFactory)
{
    public ConcurrentQueue<string> Calls { get; } = new();
    public ImmutableArray<TestDescriptor> Present { get; set; } = [];
    public Func<CancellationToken, ValueTask> Connect { get; set; }
    public Func<IDeviceWatcher<TestDescriptor>> Watcher { get; set; }
    public Func<TestDescriptor, RGBDevice> Device { get; set; }
    public Func<RGBDevice, TestDescriptor, bool> Rebind { get; set; }
    public TimeSpan DefaultInterval { get; set; }
    public ChannelWatcher<TestDescriptor> ChannelWatcher { get; private set; }

    private int _enumerateCount;
    public int EnumerateCount => Volatile.Read(ref _enumerateCount);

    // Not part of Calls, an enumeration of the watcher ended
    private int _enumerationsEnded;
    public int EnumerationsEnded => Volatile.Read(ref _enumerationsEnded);

    // Not part of Calls, events the provider took from the watcher and posted to the reconciler
    private int _forwardedEvents;
    public int ForwardedEvents => Volatile.Read(ref _forwardedEvents);

    public int ConnectCount => Calls.Count(x => x == "connect");
    public RGBDeviceProviderOptions CurrentOptions => Options;

    public bool SupportsHandoff { get; set; }
    public bool IsExclusive { get; set; }
    public Func<ValueTask> OnRelease { get; set; }
    public Func<ValueTask> OnResume { get; set; }

    // Not part of Calls, it runs on the loop thread whenever a write succeeded
    public Action<int> PassCompleted { get; set; }
    public UpdateResult PassResult { get; set; } = UpdateResult.Ok;

    protected override TimeSpan DefaultMinUpdateInterval => DefaultInterval;

    protected override UpdateResult OnUpdatePassCompleted(int group)
    {
        PassCompleted?.Invoke(group);
        return PassResult;
    }
    public override bool SupportsControlHandoff => SupportsHandoff;
    protected override bool IsExclusivePerProcess => IsExclusive;

    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        Calls.Enqueue("release");
        return OnRelease?.Invoke() ?? ValueTask.CompletedTask;
    }

    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        Calls.Enqueue("resume");
        return OnResume?.Invoke() ?? ValueTask.CompletedTask;
    }

    protected override async ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        Calls.Enqueue("connect");
        if (Connect != null)
            await Connect(cancellationToken);
    }

    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        Calls.Enqueue("disconnect");
        return ValueTask.CompletedTask;
    }

    protected override IDeviceWatcher<TestDescriptor> CreateWatcher()
    {
        Calls.Enqueue("watch");
        IDeviceWatcher<TestDescriptor> watcher = Watcher?.Invoke() ?? (ChannelWatcher = new ChannelWatcher<TestDescriptor>(_ =>
        {
            Interlocked.Increment(ref _enumerateCount);
            return ValueTask.FromResult(Present);
        }));
        return new RecordingWatcher(watcher, Calls, () => Interlocked.Increment(ref _enumerationsEnded), () => Interlocked.Increment(ref _forwardedEvents));
    }

    protected override bool TryRebind(RGBDevice device, TestDescriptor descriptor)
    {
        Calls.Enqueue($"rebind {descriptor.Key}");
        return Rebind?.Invoke(device, descriptor) ?? false;
    }

    protected override RGBDevice CreateDevice(TestDescriptor descriptor)
    {
        Calls.Enqueue($"create {descriptor.Key}");
        if (Device != null) return Device(descriptor);

        TestDevice device = TestDevice.CreateForProvider(descriptor.Id, GetDeviceName(descriptor), GetUpdateLoop());
        device.TestQueue.Disposed = () => Calls.Enqueue($"dispose {descriptor.Key}");
        device.TestQueue.Rebound = () => Calls.Enqueue($"rebound {descriptor.Key}");
        return device;
    }

    public DeviceUpdateLoop Loop(int group = 0) => GetUpdateLoop(group);
    public void LoseSession(Exception reason = null) => ReportSessionLost(reason);
    public string NameOf(TestDescriptor descriptor) => GetDeviceName(descriptor);

    private sealed class RecordingWatcher(IDeviceWatcher<TestDescriptor> watcher, ConcurrentQueue<string> calls, Action enumerationEnded, Action forwarded) : IDeviceWatcher<TestDescriptor>
    {
        public async IAsyncEnumerable<DeviceEvent<TestDescriptor>> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            try
            {
                await foreach (DeviceEvent<TestDescriptor> deviceEvent in watcher.WatchAsync(cancellationToken))
                {
                    yield return deviceEvent;

                    // The provider asks for the next event only after it posted this one
                    forwarded();
                }
            }
            finally
            {
                enumerationEnded();
            }
        }

        public async ValueTask DisposeAsync()
        {
            calls.Enqueue("watcher disposed");
            await watcher.DisposeAsync();
        }
    }
}
