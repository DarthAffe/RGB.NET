using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.Logitech.HID;

namespace RGB.NET.Devices.Tests.Logitech;

[TestClass]
public class LightspeedReceiverTest
{
    #region Helper

    private static byte[] Report(byte deviceIndex, byte subId, byte register, byte data0 = 0, byte data1 = 0, byte data2 = 0)
        => [0x10, deviceIndex, subId, register, data0, data1, data2];

    // A receiver answering with the specified reports, one per read
    private sealed class ReceiverStream(params byte[][] reports) : Stream
    {
        private readonly Queue<byte[]> _reports = new(reports);

        public List<byte[]> Written { get; } = [];

        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (!_reports.TryDequeue(out byte[] report)) throw new TimeoutException();

            report.CopyTo(buffer, offset);
            return report.Length;
        }

        public override void Write(byte[] buffer, int offset, int count) => Written.Add(buffer[offset..(offset + count)]);

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheConnectedDevicesAreRead()
    {
        ReceiverStream stream = new(Report(0xFF, 0x81, 0x00, data1: 0x01),
                                    Report(0xFF, 0x81, 0x02, data1: 0x02),
                                    Report(0x01, 0x41, 0x04, 0x00, 0x7F, 0x40),
                                    Report(0xFF, 0x80, 0x02),
                                    Report(0x02, 0x41, 0x04, 0x00, 0x87, 0x40));

        CollectionAssert.AreEqual(new[] { 0x407F, 0x4087 }, LightspeedReceiver.ReadWirelessProductIds(stream));

        Assert.HasCount(3, stream.Written);
        CollectionAssert.AreEqual(Report(0xFF, 0x81, 0x00), stream.Written[0]);
        CollectionAssert.AreEqual(Report(0xFF, 0x81, 0x02), stream.Written[1]);
        CollectionAssert.AreEqual(Report(0xFF, 0x80, 0x02, 0x02), stream.Written[2]);
    }

    [TestMethod]
    public void WirelessNotificationsAreTurnedOn()
    {
        ReceiverStream stream = new(Report(0xFF, 0x81, 0x00),
                                    Report(0xFF, 0x80, 0x00),
                                    Report(0xFF, 0x81, 0x02, data1: 0x01),
                                    Report(0xFF, 0x80, 0x02),
                                    Report(0x01, 0x41, 0x04, 0x00, 0x5F, 0x40));

        CollectionAssert.AreEqual(new[] { 0x405F }, LightspeedReceiver.ReadWirelessProductIds(stream));

        Assert.HasCount(4, stream.Written);
        CollectionAssert.AreEqual(Report(0xFF, 0x80, 0x00, 0x00, 0x01), stream.Written[1]);
    }

    [TestMethod]
    public void AReceiverWithoutDevicesIsntAskedForThem()
    {
        ReceiverStream stream = new(Report(0xFF, 0x81, 0x00, data1: 0x01),
                                    Report(0xFF, 0x81, 0x02));

        Assert.IsEmpty(LightspeedReceiver.ReadWirelessProductIds(stream));
        Assert.HasCount(2, stream.Written);
    }

    [TestMethod]
    public void ShortReportsAreRejected()
    {
        byte[] tooShort = [0x10, 0xFF, 0x81];

        Assert.ThrowsExactly<IOException>(() => LightspeedReceiver.ReadWirelessProductIds(new ReceiverStream(tooShort)));
    }

    [TestMethod]
    public void AMissingAnswerIsATimeout()
        => Assert.ThrowsExactly<TimeoutException>(() => LightspeedReceiver.ReadWirelessProductIds(new ReceiverStream(Report(0xFF, 0x81, 0x00, data1: 0x01))));

    #endregion
}
