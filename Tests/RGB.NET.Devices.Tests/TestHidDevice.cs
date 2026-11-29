using System;
using HidSharp;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// A HID-interface that only has ids, for the detection rules of the providers.
/// </summary>
internal sealed class TestHidDevice(int vendorId, int productId) : HidDevice
{
    public override string DevicePath => $"{vendorId:X4}:{productId:X4}";
    public override int VendorID => vendorId;
    public override int ProductID => productId;
    public override int ReleaseNumberBcd => 0;

    public override string GetFileSystemName() => DevicePath;
    public override string GetManufacturer(GetStringFlags flags) => "Test";
    public override string GetProductName(GetStringFlags flags) => "Test";
    public override string GetSerialNumber(GetStringFlags flags) => DevicePath;
    public override int GetMaxInputReportLength() => 0;
    public override int GetMaxOutputReportLength() => 0;
    public override int GetMaxFeatureReportLength() => 0;
    public override byte[] GetRawReportDescriptor() => [];
    public override bool HasImplementationDetail(Guid detail) => false;

    protected override DeviceStream OpenDeviceDirectly(OpenConfiguration openConfig) => throw new NotSupportedException();
}
