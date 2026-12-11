using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using HidSharp;
using Microsoft.Extensions.Time.Testing;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID.Tests;

internal sealed record TestDescriptor(string Key) : DeviceDescriptor(new DeviceId("Test", Key), RGBDeviceType.Keyboard, "Test", "Test");

/// <summary>
/// A HID-interface. A <c>null</c> product name throws like an interface that does not answer; a feature report lets the interface be opened to read it.
/// The max feature report length stands for a longer feature report of the interface, like the LampArray update reports.
/// </summary>
internal sealed class TestHidDevice(int vendorId, int productId, string path, string productName = "Test", byte[] reportDescriptor = null, byte[] feature = null,
                                    int maxFeatureReportLength = 0) : HidDevice
{

    private int _openCount;
    public int OpenCount => Volatile.Read(ref _openCount);

    // The next opens throw like an interface another program holds for a moment
    private int _failingOpens;
    public int FailingOpens { set => Volatile.Write(ref _failingOpens, value); }

    public override string DevicePath => path;
    public override int VendorID => vendorId;
    public override int ProductID => productId;
    public override int ReleaseNumberBcd => 0;

    public override string GetFileSystemName() => path;
    public override string GetManufacturer(GetStringFlags flags) => "Test";
    public override string GetProductName(GetStringFlags flags) => productName ?? throw new IOException("The interface does not answer.");
    public override string GetSerialNumber(GetStringFlags flags) => path;
    public override int GetMaxInputReportLength() => 0;
    public override int GetMaxOutputReportLength() => 0;
    public override int GetMaxFeatureReportLength() => Math.Max(feature?.Length ?? 0, maxFeatureReportLength);
    public override byte[] GetRawReportDescriptor() => reportDescriptor ?? [];
    public override bool HasImplementationDetail(Guid detail) => false;

    protected override DeviceStream OpenDeviceDirectly(OpenConfiguration openConfig)
    {
        Interlocked.Increment(ref _openCount);
        if (Interlocked.Decrement(ref _failingOpens) >= 0) throw new IOException("The interface is held.");

        return feature != null ? new TestHidStream(this, feature) : throw new IOException("The interface cannot be opened.");
    }
}

/// <summary>
/// A stream that only answers feature reports with the configured data.
/// </summary>
/// <remarks>
/// Like Windows it fails for a buffer shorter than the longest feature report of the interface.
/// </remarks>
internal sealed class TestHidStream(HidDevice device, byte[] feature) : HidStream(device)
{
    public override int ReadTimeout { get; set; }
    public override int WriteTimeout { get; set; }

    public override void GetFeature(byte[] buffer, int offset, int count)
    {
        if (count < Device.GetMaxFeatureReportLength()) throw new IOException("The buffer is shorter than the longest feature report.");

        feature.AsSpan(0, Math.Min(count, feature.Length)).CopyTo(buffer.AsSpan(offset, count));
    }
    public override void SetFeature(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override IAsyncResult BeginRead(byte[] buffer, int offset, int count, AsyncCallback callback, object state) => throw new NotSupportedException();
    public override int EndRead(IAsyncResult asyncResult) => throw new NotSupportedException();
    public override IAsyncResult BeginWrite(byte[] buffer, int offset, int count, AsyncCallback callback, object state) => throw new NotSupportedException();
    public override void EndWrite(IAsyncResult asyncResult) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>
/// Builds the report descriptor and the attributes report of a LampArray like the one in the HID Lighting and Illumination spec.
/// </summary>
internal static class TestLampArray
{
    public const byte REPORT_ID = 1;

    public static byte[] Descriptor { get; } =
    [
        0x05, 0x59,                         // Usage Page (Lighting and Illumination)
        0x09, 0x01,                         // Usage (LampArray)
        0xA1, 0x01,                         // Collection (Application)
        0x85, REPORT_ID,                    //   Report ID
        0x09, 0x02,                         //   Usage (LampArrayAttributesReport)
        0xA1, 0x02,                         //   Collection (Logical)
        0x09, 0x03,                         //     Usage (LampCount)
        0x15, 0x00,                         //     Logical Minimum (0)
        0x27, 0xFF, 0xFF, 0x00, 0x00,       //     Logical Maximum (65535)
        0x75, 0x10,                         //     Report Size (16)
        0x95, 0x01,                         //     Report Count (1)
        0xB1, 0x03,                         //     Feature (Constant, Variable)
        0x09, 0x04, 0x09, 0x05, 0x09, 0x06, //     Usage (BoundingBoxWidth, Height, Depth)
        0x09, 0x07, 0x09, 0x08,             //     Usage (LampArrayKind, MinUpdateIntervalInMicroseconds)
        0x15, 0x00,                         //     Logical Minimum (0)
        0x27, 0xFF, 0xFF, 0xFF, 0x7F,       //     Logical Maximum (2147483647)
        0x75, 0x20,                         //     Report Size (32)
        0x95, 0x05,                         //     Report Count (5)
        0xB1, 0x03,                         //     Feature (Constant, Variable)
        0xC0,                               //   End Collection
        0xC0                                // End Collection
    ];

    public static byte[] Attributes(LampArrayKind kind, ushort lampCount = 12, int width = 300_000, int height = 100_000, int depth = 5_000, int minUpdateInterval = 16_000)
    {
        byte[] report = new byte[23];
        report[0] = REPORT_ID;
        BinaryPrimitives.WriteUInt16LittleEndian(report.AsSpan(1), lampCount);
        BinaryPrimitives.WriteInt32LittleEndian(report.AsSpan(3), width);
        BinaryPrimitives.WriteInt32LittleEndian(report.AsSpan(7), height);
        BinaryPrimitives.WriteInt32LittleEndian(report.AsSpan(11), depth);
        BinaryPrimitives.WriteInt32LittleEndian(report.AsSpan(15), (int)kind);
        BinaryPrimitives.WriteInt32LittleEndian(report.AsSpan(19), minUpdateInterval);
        return report;
    }

    public static TestHidDevice Device(int vendorId, int productId, string path, LampArrayKind kind, string productName = "Test")
        => new(vendorId, productId, path, productName, Descriptor, Attributes(kind));
}

/// <summary>
/// The HID-devices the watchers find instead of the ones of this machine, given to them in their options.
/// </summary>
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
        // Counted after it is registered, otherwise an advance can happen before the timer exists
        ITimer timer = base.CreateTimer(callback, state, dueTime, period);
        Interlocked.Increment(ref _timers);
        return timer;
    }
}
