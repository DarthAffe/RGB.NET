using System;
using System.IO;
using HidSharp;
using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;
using RGB.NET.Devices.PicoPi.Protocol;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
/// <summary>
/// Represents the bulk-interface of a Pico, accessed through libusb. It carries the frames as they are.
/// </summary>
/// <remarks>
/// Windows binds WinUSB to it for firmware v2. Older firmware needed a driver installed with Zadig.
/// </remarks>
internal sealed class PicoPiBulkTransport : FirmwareTransport
{
    #region Constants

    private const int INTERFACE = 1;

    // a read takes one packet, so it never waits for more after a full one
    private const int PACKET_SIZE = 64;

    #endregion

    #region Properties & Fields

    private readonly UsbContext _context;
    private readonly IUsbDevice _device;
    private readonly UsbEndpointWriter _writer;
    private readonly UsbEndpointReader _reader;
    private readonly int _timeout;

    #endregion

    #region Constructors

    private PicoPiBulkTransport(UsbContext context, IUsbDevice device, UsbEndpointWriter writer, UsbEndpointReader reader, TimeSpan timeout)
    {
        this._context = context;
        this._device = device;
        this._writer = writer;
        this._reader = reader;
        this._timeout = (int)timeout.TotalMilliseconds;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the bulk-interface of the Pico with the specified HID-interface.
    /// </summary>
    /// <param name="hidDevice">The HID-interface of the Pico.</param>
    /// <param name="timeout">The time a read or write may take.</param>
    /// <returns>The opened transport.</returns>
    /// <exception cref="IOException">The Pico isn't found through libusb or its interface is used by another application.</exception>
    /// <exception cref="DllNotFoundException">libusb isn't available.</exception>
    internal static PicoPiBulkTransport Open(HidDevice hidDevice, TimeSpan timeout)
    {
        UsbContext context = new GuardedUsbContext();
        IUsbDevice? bulkDevice = null;
        try
        {
            string serialNumber = hidDevice.GetSerialNumber();

            // DarthAffe 24.04.2021: Not using .Find as it's not returning the device :(
            foreach (IUsbDevice device in context.List())
            {
                if ((bulkDevice == null) && (device.VendorId == hidDevice.VendorID) && (device.ProductId == hidDevice.ProductID) && IsSerialNumber(device, serialNumber))
                    bulkDevice = device;
                else
                    device.Dispose();
            }

            if (bulkDevice == null) throw new IOException("The bulk-interface of the Pico isn't found through libusb.");
            if (!bulkDevice.ClaimInterface(INTERFACE)) throw new IOException("The bulk-interface of the Pico is used by another application.");

            UsbEndpointWriter writer = bulkDevice.OpenEndpointWriter(WriteEndpointID.Ep02, EndpointType.Bulk);
            UsbEndpointReader reader = bulkDevice.OpenEndpointReader(ReadEndpointID.Ep02, PACKET_SIZE, EndpointType.Bulk);

            return new PicoPiBulkTransport(context, bulkDevice, writer, reader, timeout);
        }
        catch
        {
            try { bulkDevice?.Dispose(); } catch { /**/ }
            try { context.Dispose(); } catch { /**/ }
            throw;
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
    internal override void Write(ReadOnlySpan<byte> data)
    {
        Error error = _writer.Write(data, 0, data.Length, _timeout, out int _);
        ThrowIfFailed(error, "write");
    }

    /// <inheritdoc />
    internal override int Read(Span<byte> buffer)
    {
        Error error = _reader.Read(buffer[..Math.Min(buffer.Length, PACKET_SIZE)], _timeout, out int read);

        // what arrived before the timeout counts
        if (read > 0) return read;

        ThrowIfFailed(error, "read");
        throw new EndOfStreamException("The bulk-interface of the Pico sent nothing.");
    }

    private static void ThrowIfFailed(Error error, string operation)
    {
        if (error == Error.Success) return;
        if (error == Error.Timeout) throw new TimeoutException($"The bulk-{operation} timed out.");

        throw new IOException($"The bulk-{operation} failed: {error}.");
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        try { _device.ReleaseInterface(INTERFACE); } catch { /**/ }
        _device.Dispose();
        _context.Dispose();
    }

    #endregion
}
