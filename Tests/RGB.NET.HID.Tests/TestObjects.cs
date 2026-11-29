using System;
using System.Collections.Generic;
using System.Threading;
using HidSharp;
using Microsoft.Extensions.Time.Testing;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID.Tests;

internal sealed record TestDescriptor(string Key) : DeviceDescriptor(new DeviceId("Test", Key), RGBDeviceType.Keyboard, "Test", "Test");

internal sealed class TestHidDevice(int vendorId, int productId, string path) : HidDevice
{
    public override string DevicePath => path;
    public override int VendorID => vendorId;
    public override int ProductID => productId;
    public override int ReleaseNumberBcd => 0;

    public override string GetFileSystemName() => path;
    public override string GetManufacturer(GetStringFlags flags) => "Test";
    public override string GetProductName(GetStringFlags flags) => "Test";
    public override string GetSerialNumber(GetStringFlags flags) => path;
    public override int GetMaxInputReportLength() => 0;
    public override int GetMaxOutputReportLength() => 0;
    public override int GetMaxFeatureReportLength() => 0;
    public override byte[] GetRawReportDescriptor() => [];
    public override bool HasImplementationDetail(Guid detail) => false;

    protected override DeviceStream OpenDeviceDirectly(OpenConfiguration openConfig) => throw new NotSupportedException();
}

internal sealed class TestHidDeviceList : IHidDeviceList
{
    private readonly Lock _lock = new();
    private List<HidDevice> _devices = [];

    public event EventHandler Changed;

    public int SubscriberCount => Changed?.GetInvocationList().Length ?? 0;

    public IEnumerable<HidDevice> GetHidDevices()
    {
        lock (_lock)
            return _devices;
    }

    public void Set(params HidDevice[] devices)
    {
        lock (_lock)
            _devices = [.. devices];
    }

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// Counts the created timers, so a test knows a delay is registered before it advances the time.
/// </summary>
internal sealed class CountingTimeProvider : FakeTimeProvider
{
    private int _timers;

    public int Timers => Volatile.Read(ref _timers);

    public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
    {
        // counted after it's registered, otherwise an advance can happen before the timer exists
        ITimer timer = base.CreateTimer(callback, state, dueTime, period);
        Interlocked.Increment(ref _timers);
        return timer;
    }
}
