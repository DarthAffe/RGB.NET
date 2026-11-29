using System;
using System.IO;
using HidSharp;
using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents the bulk-endpoint of a Pico.
/// </summary>
internal interface IPicoPiBulkEndpoint : IDisposable
{
    /// <summary>
    /// Writes the specified data to the endpoint.
    /// </summary>
    /// <param name="data">The data to write.</param>
    /// <exception cref="IOException">The data couldn't be written.</exception>
    void Write(ReadOnlySpan<byte> data);
}

/// <summary>
/// Represents the bulk-endpoint of a Pico, accessed through libusb.
/// </summary>
/// <remarks>
/// Using this requires the libusb driver to be installed!
/// </remarks>
internal sealed class PicoPiLibUsbEndpoint : IPicoPiBulkEndpoint
{
    #region Constants

    private const int INTERFACE = 1;
    private const int TIMEOUT = 1000;

    #endregion

    #region Properties & Fields

    private readonly UsbContext _context;
    private readonly IUsbDevice _device;
    private readonly UsbEndpointWriter _writer;

    #endregion

    #region Constructors

    private PicoPiLibUsbEndpoint(UsbContext context, IUsbDevice device, UsbEndpointWriter writer)
    {
        this._context = context;
        this._device = device;
        this._writer = writer;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the bulk-endpoint of the Pico with the specified HID-interface.
    /// </summary>
    /// <param name="hidDevice">The HID-interface of the Pico.</param>
    /// <returns>The endpoint, <c>null</c> if the firmware has no bulk support or the libusb driver isn't installed.</returns>
    internal static PicoPiLibUsbEndpoint? TryOpen(HidDevice hidDevice)
    {
        UsbContext? context = null;
        IUsbDevice? bulkDevice = null;
        try
        {
            context = new UsbContext();
            string serialNumber = hidDevice.GetSerialNumber();

            // DarthAffe 24.04.2021: Not using .Find as it's not returning the device :(
            foreach (IUsbDevice device in context.List())
            {
                if ((bulkDevice == null) && (device.VendorId == hidDevice.VendorID) && (device.ProductId == hidDevice.ProductID) && IsSerialNumber(device, serialNumber))
                    bulkDevice = device;
                else
                    device.Dispose();
            }

            if (bulkDevice == null)
            {
                context.Dispose();
                return null;
            }

            bulkDevice.ClaimInterface(INTERFACE);
            UsbEndpointWriter writer = bulkDevice.OpenEndpointWriter(WriteEndpointID.Ep02, EndpointType.Bulk);

            return new PicoPiLibUsbEndpoint(context, bulkDevice, writer);
        }
        catch
        {
            try { bulkDevice?.Dispose(); } catch { /**/ }
            try { context?.Dispose(); } catch { /**/ }
            return null;
        }
    }

    private static bool IsSerialNumber(IUsbDevice device, string serialNumber)
    {
        try
        {
            device.Open();
            return device.Info.SerialNumber == serialNumber;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Write(ReadOnlySpan<byte> data)
    {
        Error error = _writer.Write(data, 0, data.Length, TIMEOUT, out int _);
        if (error != Error.Success)
            throw new IOException($"The bulk-update failed: {error}.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try { _device.ReleaseInterface(INTERFACE); } catch { /**/ }
        _device.Dispose();
        _context.Dispose();
    }

    #endregion
}
