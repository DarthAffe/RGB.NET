using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.PicoPi;

namespace RGB.NET.Devices.Tests.PicoPi;

[TestClass]
public class PicoPiSDKTest
{
    #region Constants

    private const int REPORT_LENGTH = 65;

    private static readonly byte[] ID = [0xE6, 0x60, 0x58, 0x38, 0x83, 0x3A, 0x2B, 0x2F];

    #endregion

    #region Helper

    private static TestPicoPiStream Stream() => new(ID, 3, (50, 2), (10, 3));

    private static PicoPiSDK Sdk(TestPicoPiStream stream, TestPicoPiBulkEndpoint bulk = null)
    {
        PicoPiSDK sdk = new(REPORT_LENGTH, REPORT_LENGTH, stream, null, () => bulk);
        stream.Written.Clear();
        return sdk;
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheFirmwareInfoIsRead()
    {
        using PicoPiSDK sdk = Sdk(Stream());

        Assert.AreEqual("E6605838833A2B2F", sdk.Id);
        Assert.AreEqual(3, sdk.Version);
        CollectionAssert.AreEqual(new[] { (1, 50, 2), (2, 10, 3) }, sdk.Channels.ToArray());
        Assert.IsFalse(sdk.IsBulkSupported);
    }

    [TestMethod]
    public void AKnownFirmwareInfoIsntReadAgain()
    {
        TestPicoPiStream stream = Stream();
        using PicoPiSDK sdk = new(REPORT_LENGTH, REPORT_LENGTH, stream, new PicoPiFirmwareInfo("Known", 1, [(1, 5, 0)]), () => null);

        Assert.IsEmpty(stream.Written);
        Assert.AreEqual("Known", sdk.Id);
    }

    [TestMethod]
    public void AShortAnswerFails()
    {
        TestPicoPiStream stream = new(ID, 3, (50, 2)) { AnswersTooShort = true };

        Assert.ThrowsExactly<IOException>(() => PicoPiSDK.ReadFirmwareInfo(stream, REPORT_LENGTH));
    }

    [TestMethod]
    public void AFailedReadClosesTheStream()
    {
        TestPicoPiStream stream = new(ID, 3, (50, 2)) { AnswersTooShort = true };

        Assert.ThrowsExactly<IOException>(() => new PicoPiSDK(REPORT_LENGTH, REPORT_LENGTH, stream, null, () => null));
        Assert.IsTrue(stream.IsDisposed);
    }

    [TestMethod]
    public void HidUpdatesAreSplitIntoChunks()
    {
        TestPicoPiStream stream = Stream();
        using PicoPiSDK sdk = Sdk(stream);

        byte[] data = [.. Enumerable.Range(0, 50 * 3).Select(x => (byte)x)];
        sdk.SendHidUpdate(data, 1);

        Assert.HasCount(3, stream.Written);
        for (int i = 0; i < 3; i++)
        {
            byte[] report = stream.Written[i];
            Assert.HasCount(REPORT_LENGTH - 1, report);
            Assert.AreEqual(0x11, report[1]);
            // only the last chunk applies the colors
            Assert.AreEqual(i == 2 ? 1 : 0, report[2]);
            Assert.AreEqual(i, report[3]);
        }

        CollectionAssert.AreEqual(data[..60], stream.Written[0][4..]);
        CollectionAssert.AreEqual(data[120..], stream.Written[2][4..34]);
    }

    [TestMethod]
    public void BulkUpdatesAreSentWithOneTransferPerFlush()
    {
        TestPicoPiBulkEndpoint bulk = new();
        using PicoPiSDK sdk = Sdk(Stream(), bulk);

        sdk.SendBulkUpdate([1, 2, 3], 1);
        sdk.SendBulkUpdate([4, 5, 6, 7, 8, 9], 2);
        Assert.IsEmpty(bulk.Written);

        sdk.FlushBulk();
        sdk.FlushBulk();

        Assert.HasCount(1, bulk.Written);
        CollectionAssert.AreEqual(new byte[] { 0x00, 15, 0x12, 0x00, 3, 1, 2, 3, 0x22, 0x00, 6, 4, 5, 6, 7, 8, 9 }, bulk.Written[0]);
    }

    [TestMethod]
    public void AFailedFlushStartsFresh()
    {
        TestPicoPiBulkEndpoint bulk = new() { Fails = true };
        using PicoPiSDK sdk = Sdk(Stream(), bulk);

        sdk.SendBulkUpdate([1, 2, 3], 1);
        Assert.ThrowsExactly<IOException>(sdk.FlushBulk);

        bulk.Fails = false;
        sdk.SendBulkUpdate([4, 5, 6], 2);
        sdk.FlushBulk();

        CollectionAssert.AreEqual(new byte[] { 0x00, 6, 0x22, 0x00, 3, 4, 5, 6 }, bulk.Written.Single());
    }

    [TestMethod]
    public void TheSameChannelTwiceSendsTheFirstOne()
    {
        TestPicoPiBulkEndpoint bulk = new();
        using PicoPiSDK sdk = Sdk(Stream(), bulk);

        byte[] channel = new byte[50 * 3];
        sdk.SendBulkUpdate(channel, 1);
        sdk.SendBulkUpdate(new byte[10 * 3], 2);
        sdk.SendBulkUpdate(channel, 1);
        sdk.FlushBulk();

        Assert.HasCount(2, bulk.Written);
        Assert.HasCount(2 + 3 + 150 + 3 + 30, bulk.Written[0]);
        Assert.HasCount(2 + 3 + 150, bulk.Written[1]);
    }

    [TestMethod]
    public void BulkUpdatesWithoutSupportAreIgnored()
    {
        TestPicoPiStream stream = Stream();
        using PicoPiSDK sdk = Sdk(stream);

        sdk.SendBulkUpdate([1, 2, 3], 1);
        sdk.FlushBulk();

        Assert.IsEmpty(stream.Written);
    }

    [TestMethod]
    public void ResetTurnsEveryChannelOff()
    {
        TestPicoPiStream stream = Stream();
        using PicoPiSDK sdk = Sdk(stream);

        sdk.Reset();

        // 50 leds need three reports, 10 one
        CollectionAssert.AreEqual(new byte[] { 0x11, 0x11, 0x11, 0x21 }, stream.Written.Select(x => x[1]).ToArray());
        Assert.IsTrue(stream.Written.All(x => x[4..].All(b => b == 0)));
    }

    [TestMethod]
    public void TheLedCountsOfAllChannelsAreConfigured()
    {
        TestPicoPiStream stream = Stream();
        using PicoPiSDK sdk = Sdk(stream);

        sdk.SetLedCounts((2, 20));

        CollectionAssert.AreEqual(new byte[] { 0x00, 0x0A, 50, 20 }, stream.Written.Single());
    }

    [TestMethod]
    public void DisposeClosesTheStreamAndTheBulkEndpoint()
    {
        TestPicoPiStream stream = Stream();
        TestPicoPiBulkEndpoint bulk = new();

        Sdk(stream, bulk).Dispose();

        Assert.IsTrue(stream.IsDisposed);
        Assert.IsTrue(bulk.IsDisposed);
        // the leds keep their colors
        Assert.IsEmpty(stream.Written);
    }

    #endregion
}
