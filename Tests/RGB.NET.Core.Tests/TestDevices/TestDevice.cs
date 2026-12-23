using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.TestDevices;

internal sealed class TestDeviceInfo : IRGBDeviceInfo
{
    public RGBDeviceType DeviceType { get; init; } = RGBDeviceType.Unknown;
    public string DeviceName { get; init; } = "Test Device";
    public string Manufacturer => "Test";
    public string Model => "Test";
}

internal sealed class TestProvider : IRGBDeviceProvider
{
    public List<IRGBDevice> DeviceList { get; } = [];

    bool IRGBDeviceProvider.IsCoreImplementation => true;

    public string Name => "Test";
    public ProviderState State => ProviderState.Ready;
    public ProviderProblem Problem => null;
    public ImmutableArray<IRGBDevice> Devices => [.. DeviceList];
    public bool SupportsControlHandoff => false;

    public event EventHandler<DevicesChangedEventArgs> DevicesChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<ProviderStateChangedEventArgs> StateChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<DeviceConnectionChangedEventArgs> DeviceConnectionChanged
    {
        add { }
        remove { }
    }

    public Func<Task<ProviderStartResult>> StartHandler { get; init; }

    public Task<ProviderStartResult> StartAsync(CancellationToken cancellationToken = default) => StartHandler?.Invoke() ?? Task.FromResult(new ProviderStartResult(State, Devices, []));
    public Task WaitForPendingWritesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ReleaseControlAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ResumeControlAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void RequestRescan() { }
    public bool Remove(IRGBDevice device) => false;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    public void Dispose() { }
}

internal sealed record TestBatch((int Slot, int Key, Core.Color Color)[] Changed, int[] Keys, Core.Color[] Colors, bool IsFlush);

internal sealed class TestQueue(DeviceUpdateLoop loop, int colorResolution) : UpdateQueue<int>(loop, colorResolution)
{
    public List<TestBatch> Batches { get; } = [];
    public UpdateResult Result { get; set; } = UpdateResult.Ok;
    public Action Disposed { get; set; }
    public Action Rebound { get; set; }

    // Runs on the loop thread in every write, after the batch is recorded
    public Action DuringUpdate { get; set; }

    protected override void OnRebind() => Rebound?.Invoke();

    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        Batches.Add(new TestBatch([.. batch.Changed.ToArray().Select(x => (x.Slot, x.Key, x.Color))], batch.Keys.ToArray(), batch.Colors.ToArray(), batch.IsFlush));
        DuringUpdate?.Invoke();
        return Result;
    }

    protected override void OnDisposed() => Disposed?.Invoke();

    public void Resend() => RequestResend();

    /// <summary>
    /// Writes the pending changes, <c>null</c> if there were none.
    /// </summary>
    public TestBatch Write()
    {
        int count = Batches.Count;
        Process(false);
        return Batches.Count > count ? Batches[^1] : null;
    }
}

/// <summary>
/// A device whose queue sits on a stopped loop, so commits only mark the changes and tests write with <see cref="TestQueue.Write"/>.
/// </summary>
internal sealed class TestDevice : RGBDevice<TestDeviceInfo, int>
{
    private readonly Action<LedCollection.Builder> _initializeLeds;
    private readonly Func<LedId, bool> _isSendable;

    public TestQueue TestQueue => (TestQueue)Queue;

    private TestDevice(DeviceId id, TestDeviceInfo info, TestQueue queue, Action<LedCollection.Builder> initializeLeds, Func<LedId, bool> isSendable)
        : base(id, info, queue)
    {
        this._initializeLeds = initializeLeds;
        this._isSendable = isSendable;
    }

    public static TestDevice Create(Action<LedCollection.Builder> initializeLeds, Func<LedId, bool> isSendable = null, string hardwareKey = "test", int colorResolution = 255,
                                    RGBDeviceType deviceType = RGBDeviceType.Unknown)
    {
        DeviceUpdateLoop loop = new("Test");
        loop.StopAsync();

        TestDevice device = new(new DeviceId("Test", hardwareKey), new TestDeviceInfo { DeviceType = deviceType }, new TestQueue(loop, colorResolution), initializeLeds, isSendable ?? (_ => true));
        TestProvider provider = new();
        provider.DeviceList.Add(device);
        device.Provider = provider;
        device.Initialize();
        return device;
    }

    /// <summary>
    /// Creates a device for a provider, writing on the specified loop. The provider initializes it.
    /// </summary>
    public static TestDevice CreateForProvider(DeviceId id, string deviceName, DeviceUpdateLoop loop, int ledCount = 2)
        => new(id, new TestDeviceInfo { DeviceName = deviceName }, new TestQueue(loop, 255), leds =>
        {
            for (int i = 0; i < ledCount; i++)
                leds.Add(LedId.Keyboard_Escape + i, new Point(i * 10, 0), new Size(10, 10));
        }, _ => true);

    /// <summary>
    /// Creates a device without LEDs that is written by the queue of the specified device.
    /// </summary>
    public static TestDevice CreateSharingQueue(TestDevice device)
        => new(new DeviceId("Test", "sharing"), new TestDeviceInfo(), device.TestQueue, _ => { }, _ => true);

    /// <summary>
    /// Creates a device with the specified number of LEDs in a row, 10x10 each, starting at Keyboard_Escape.
    /// </summary>
    public static TestDevice CreateRow(int ledCount, Func<LedId, bool> isSendable = null, string hardwareKey = "test", int colorResolution = 255,
                                       RGBDeviceType deviceType = RGBDeviceType.Unknown)
        => Create(leds =>
        {
            for (int i = 0; i < ledCount; i++)
                leds.Add(LedId.Keyboard_Escape + i, new Point(i * 10, 0), new Size(10, 10));
        }, isSendable, hardwareKey, colorResolution, deviceType);

    /// <summary>
    /// Changes the connection state and raises the events, like the provider does.
    /// </summary>
    public void SetConnectionState(DeviceConnectionState state, ConnectionChangeReason reason, Exception exception = null)
    {
        DeviceConnectionChangedEventArgs args = ChangeConnectionState(state, reason, exception);
        if (args != null)
            RaiseConnectionChanged(args, ex => throw new AssertFailedException("A handler failed.", ex));
    }

    protected override void InitializeLeds(LedCollection.Builder leds) => _initializeLeds(leds);

    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = (int)id;
        return _isSendable(id);
    }
}
