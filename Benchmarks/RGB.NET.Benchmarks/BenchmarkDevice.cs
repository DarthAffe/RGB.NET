using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Benchmarks;

/// <summary>
/// A device with a row of LEDs. Its queue sits on a stopped loop, so only the frame is measured and nothing is written, unless a running loop is passed in.
/// </summary>
internal sealed class BenchmarkDevice : RGBDevice<BenchmarkDevice.Info, int>
{
    #region Properties & Fields

    private readonly int _ledCount;
    private readonly DeviceUpdateLoop? _ownedLoop;

    #endregion

    #region Constructors

    private BenchmarkDevice(int ledCount, string hardwareKey, DeviceUpdateLoop loop, bool ownsLoop)
        : base(new DeviceId("Benchmark", hardwareKey), new Info(), new BenchmarkQueue(loop))
    {
        this._ledCount = ledCount;
        this._ownedLoop = ownsLoop ? loop : null;
    }

    #endregion

    #region Methods

    public static BenchmarkDevice Create(int ledCount, string hardwareKey, DeviceUpdateLoop? loop = null)
    {
        bool ownsLoop = loop == null;
        if (loop == null)
        {
            loop = new DeviceUpdateLoop("Benchmark");
            loop.StopAsync().GetAwaiter().GetResult();
        }

        BenchmarkDevice device = new(ledCount, hardwareKey, loop, ownsLoop);
        BenchmarkProvider provider = new();
        provider.DeviceList.Add(device);
        device.Provider = provider;
        device.Initialize();
        return device;
    }

    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < _ledCount; i++)
            leds.Add(LedId.Custom1 + i, new Point(i * 10, 0), new Size(10, 10));
    }

    protected override bool TryResolveKey(LedId id, [MaybeNullWhen(false)] out int key)
    {
        key = (int)id;
        return true;
    }

    protected override void OnDisposed() => _ownedLoop?.Dispose();

    // Nothing writes during the cleanup, so this completes right away
    public void Dispose() => DisposeAsync().GetAwaiter().GetResult();

    #endregion

    internal sealed class Info : IRGBDeviceInfo
    {
        public RGBDeviceType DeviceType => RGBDeviceType.Unknown;
        public string DeviceName => "Benchmark Device";
        public string Manufacturer => "Benchmark";
        public string Model => "Benchmark";
    }

    private sealed class BenchmarkProvider : IRGBDeviceProvider
    {
        public List<IRGBDevice> DeviceList { get; } = [];

        bool IRGBDeviceProvider.IsCoreImplementation => true;

        public string Name => "Benchmark";
        public ProviderState State => ProviderState.Ready;
        public ProviderProblem? Problem => null;
        public ImmutableArray<IRGBDevice> Devices => [.. DeviceList];
        public bool SupportsControlHandoff => false;

        public event EventHandler<DevicesChangedEventArgs>? DevicesChanged
        {
            add { }
            remove { }
        }

        public event EventHandler<ProviderStateChangedEventArgs>? StateChanged
        {
            add { }
            remove { }
        }

        public event EventHandler<DeviceConnectionChangedEventArgs>? DeviceConnectionChanged
        {
            add { }
            remove { }
        }

        public Task<ProviderStartResult> StartAsync(CancellationToken cancellationToken = default) => Task.FromResult(new ProviderStartResult(State, Devices, []));
        public Task WaitForPendingWritesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ReleaseControlAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ResumeControlAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void RequestRescan() { }
        public bool Remove(IRGBDevice device) => false;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public void Dispose() { }
    }

    private sealed class BenchmarkQueue(DeviceUpdateLoop loop) : UpdateQueue<int>(loop)
    {
        protected override UpdateResult Update(in UpdateBatch<int> batch) => UpdateResult.Ok;
    }
}
