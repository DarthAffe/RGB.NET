using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.WS281X.Protocol;

namespace RGB.NET.Devices.Tests.WS281X;

[TestClass]
public class FirmwareProtocolTest
{
    #region Constants

    private static readonly string FIRMWARE_DIRECTORY = Path.Combine(AppContext.BaseDirectory, "Firmware");
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromMilliseconds(200);

    // HidSharp reads and writes the report id in front of the 64 bytes of the Pico
    private const int REPORT_LENGTH = 65;

    #endregion

    #region Helper

    private static readonly Lazy<Dictionary<string, byte[]>> _vectors = new(LoadVectors);

    // The bytes the C tests check as well, a copy to let a test change it
    private static byte[] Vector(string name) => [.. _vectors.Value[name]];

    private static Dictionary<string, byte[]> LoadVectors()
        => Regex.Matches(File.ReadAllText(Path.Combine(FIRMWARE_DIRECTORY, "rgbnet_vectors.h")), @"^RGBNET_VECTOR\((\w+),([^)]*)\)", RegexOptions.Multiline)
                .ToDictionary(x => x.Groups[1].Value, x => x.Groups[2].Value.Split(',', StringSplitOptions.TrimEntries).Select(b => Convert.ToByte(b, 16)).ToArray());

    private static byte[] Report(params byte[] data)
    {
        byte[] report = new byte[REPORT_LENGTH];
        report[1] = (byte)data.Length;
        data.CopyTo(report, 2);
        return report;
    }

    private static TestTransport Transport(params byte[][] reads)
    {
        TestTransport transport = new();
        foreach (byte[] read in reads)
            transport.Reads.Enqueue(read);

        return transport;
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheConstantsAreTheOnesOfTheHeader()
    {
        string header = File.ReadAllText(Path.Combine(FIRMWARE_DIRECTORY, "rgbnet_protocol.h"));
        Dictionary<string, int> values = typeof(FirmwareProtocol).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
                                                                 .Where(x => x.IsLiteral && (x.FieldType != typeof(string)))
                                                                 .ToDictionary(x => x.Name, x => Convert.ToInt32(x.GetValue(null)));

        MatchCollection defines = Regex.Matches(header, @"^#define RGBNET_(\w+) (.+)$", RegexOptions.Multiline);
        int compared = 0;
        foreach (Match define in defines)
        {
            string name = define.Groups[1].Value;
            string value = define.Groups[2].Value.Trim();

            if (value.StartsWith('"'))
            {
                Assert.AreEqual(value.Trim('"'), typeof(FirmwareProtocol).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null), name);
                compared++;
                continue;
            }

            // The sizes computed from others are only needed by the host if it has them
            bool isNumber = Regex.IsMatch(value, @"^(0x[0-9A-F]+|\d+)$");
            if (!isNumber && !values.ContainsKey(name)) continue;

            Assert.IsTrue(values.TryGetValue(name, out int actual), $"FirmwareProtocol has no {name}.");

            string expression = Regex.Replace(value, @"RGBNET_(\w+)", x => values[x.Groups[1].Value].ToString());
            expression = Regex.Replace(expression, @"0x[0-9A-F]+", x => Convert.ToInt32(x.Value, 16).ToString());
            Assert.AreEqual(Convert.ToInt32(new DataTable().Compute(expression, null)), actual, name);
            compared++;
        }

        Assert.IsGreaterThan(25, compared);
    }

    [TestMethod]
    public void TheCrcIsCrc8Smbus() => Assert.AreEqual(0xF4, FirmwareProtocol.Crc8("123456789"u8));

    [TestMethod]
    public void RequestsAreTheOnesOfTheCTests()
    {
        CollectionAssert.AreEqual(Vector("VERSION_REQUEST"), FirmwareProtocol.CreateRequest(FirmwareProtocol.TYPE_VERSION));
        CollectionAssert.AreEqual(Vector("IDENTIFY_REQUEST"), FirmwareProtocol.CreateRequest(FirmwareProtocol.TYPE_IDENTIFY));
        CollectionAssert.AreEqual(Vector("SHOW_REQUEST"), FirmwareProtocol.CreateRequest(FirmwareProtocol.TYPE_SHOW));

        byte[] set = FirmwareProtocol.CreateSet(0, 1, 2);
        new byte[] { 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00 }.CopyTo(FirmwareProtocol.GetColors(set));
        FirmwareProtocol.Seal(set);
        CollectionAssert.AreEqual(Vector("SET_REQUEST"), set);
    }

    [TestMethod]
    public void TheArgumentsOfSetAreChecked()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FirmwareProtocol.CreateSet(256, 0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FirmwareProtocol.CreateSet(0, -1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FirmwareProtocol.CreateSet(0, 65536, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FirmwareProtocol.CreateSet(0, 0, FirmwareProtocol.MAX_SET_LEDS + 1));

        Assert.AreEqual(FirmwareProtocol.MAX_SET_LEDS * 3, FirmwareProtocol.GetColors(FirmwareProtocol.CreateSet(0, 0, FirmwareProtocol.MAX_SET_LEDS)).Length);
    }

    [TestMethod]
    public void TheVersionRequestIsTheOnlyCommandV1FirmwareSees()
    {
        // The count, show and prompt of the sketch and the set of its channels, the configuration and id of the PicoPi firmware
        HashSet<byte> v1Commands = [0x01, 0x02, 0x0A, 0x0B, 0x0E, 0x0F, .. Enumerable.Range(1, 15).SelectMany(c => new[] { 0x01, 0x02, 0x0A, 0x0B }.Select(x => (byte)((c << 4) | x)))];

        byte[] request = Vector("VERSION_REQUEST");
        Assert.AreEqual(FirmwareProtocol.TYPE_VERSION, request.Single(v1Commands.Contains));

        // Over HID, the count in front of it is the version command
        using TestHidStream stream = new();
        using HidFirmwareTransport transport = new(stream, REPORT_LENGTH, REPORT_LENGTH);
        transport.Write(request);

        byte[] report = stream.Written.Single();
        Assert.AreEqual(0, report[0]);
        CollectionAssert.AreEqual(Vector("VERSION_REQUEST_REPORT"), report[1..17]);
        Assert.IsTrue(report[17..].All(x => x == 0));
    }

    [TestMethod]
    public void TheIdentityIsRead()
    {
        TestTransport transport = Transport(Vector("IDENTIFY_RESPONSE"));
        using FirmwareClient client = new(transport, TIMEOUT);

        FirmwareIdentity identity = client.Identify();

        CollectionAssert.AreEqual(Vector("IDENTIFY_REQUEST"), transport.Written.Single());
        Assert.AreEqual(2, identity.ProtocolVersion);
        Assert.AreEqual(0x0201, identity.FirmwareVersion);
        Assert.AreEqual("0102030405060708", identity.Id);
        Assert.AreEqual(8, identity.MaxLeds);
        CollectionAssert.AreEqual(new[] { new FirmwareChannel(3, 6), new FirmwareChannel(0, 7) }, identity.Channels.ToArray());
    }

    [TestMethod]
    public void IdentitiesThatDontFitAreRefused()
    {
        byte[] data = Vector("IDENTIFY_RESPONSE")[5..^1];
        Assert.IsNotNull(FirmwareProtocol.ParseIdentity(data));

        byte[] otherMagic = [.. data];
        otherMagic[0] = (byte)'X';
        Assert.ThrowsExactly<InvalidDataException>(() => FirmwareProtocol.ParseIdentity(otherMagic));
        Assert.ThrowsExactly<InvalidDataException>(() => FirmwareProtocol.ParseIdentity(data[..^1]));
        Assert.ThrowsExactly<InvalidDataException>(() => FirmwareProtocol.ParseIdentity([.. data, 0]));

        byte[] tooManyChannels = [.. data];
        tooManyChannels[21] = FirmwareProtocol.MAX_CHANNELS + 1;
        Assert.ThrowsExactly<InvalidDataException>(() => FirmwareProtocol.ParseIdentity(tooManyChannels));

        // Magic, protocol and firmware version, then the length of the id
        byte[] withoutId = [.. data[..10], 0, .. data[19..]];
        Assert.IsNull(FirmwareProtocol.ParseIdentity(withoutId).Id);
    }

    [TestMethod]
    public void TheProtocolVersionIsAsked()
    {
        TestTransport transport = Transport(Vector("VERSION_RESPONSE"));
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.AreEqual(2, client.GetProtocolVersion());
        CollectionAssert.AreEqual(Vector("VERSION_REQUEST"), transport.Written.Single());
    }

    [TestMethod]
    public void TheV1SketchIsRecognizedByItsPrompt()
    {
        TestTransport transport = Transport([FirmwareProtocol.V1_PROMPT], [FirmwareProtocol.V1_PROMPT]);
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.AreEqual(1, client.GetProtocolVersion());
    }

    [TestMethod]
    public void ASinglePromptIsNotTheV1Sketch()
    {
        TestTransport transport = Transport([FirmwareProtocol.V1_PROMPT], Vector("VERSION_RESPONSE"));
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.AreEqual(2, client.GetProtocolVersion());
        Assert.HasCount(2, transport.Written);
    }

    [TestMethod]
    public void AReadThatTimesOutEarlierIsRepeated()
    {
        TestTransport transport = Transport([], Vector("VERSION_RESPONSE"));
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.AreEqual(2, client.GetProtocolVersion());
    }

    [TestMethod]
    public void TheV1PicoPiFirmwareIsRecognizedByItsVersionReport()
    {
        using TestHidStream stream = new();
        byte[] v1Answer = new byte[REPORT_LENGTH];
        v1Answer[1] = 1;
        stream.Reads.Enqueue(v1Answer);
        stream.Reads.Enqueue(v1Answer);
        using FirmwareClient client = new(new HidFirmwareTransport(stream, REPORT_LENGTH, REPORT_LENGTH), TIMEOUT);

        Assert.AreEqual(1, client.GetProtocolVersion());
    }

    [TestMethod]
    public void AnswersAreReadFromHidReports()
    {
        using TestHidStream stream = new();

        // Only the counted bytes are read
        byte[] report = Report(Vector("VERSION_RESPONSE"));
        report[2 + Vector("VERSION_RESPONSE").Length] = FirmwareProtocol.SYNC;
        stream.Reads.Enqueue(report);

        using FirmwareClient client = new(new HidFirmwareTransport(stream, REPORT_LENGTH, REPORT_LENGTH), TIMEOUT);

        Assert.AreEqual(2, client.GetProtocolVersion());
    }

    [TestMethod]
    public void LongRequestsAreSplitIntoReports()
    {
        using TestHidStream stream = new();
        using HidFirmwareTransport transport = new(stream, REPORT_LENGTH, REPORT_LENGTH);

        byte[] set = FirmwareProtocol.CreateSet(0, 0, 30);
        transport.Write(set);

        Assert.HasCount(2, stream.Written);
        byte[] first = [0, 63, .. set[..63]];
        byte[] second = [0, 37, .. set[63..], .. new byte[REPORT_LENGTH - 2 - 37]];
        CollectionAssert.AreEqual(first, stream.Written[0]);
        CollectionAssert.AreEqual(second, stream.Written[1]);
    }

    [TestMethod]
    public void AnswersAreFoundBetweenNoise()
    {
        byte[] answer = Vector("VERSION_RESPONSE");

        // A SYNC that starts no frame, then the answer split over two reads
        TestTransport transport = Transport([0x00, FirmwareProtocol.SYNC, 0x12], answer[..3], answer[3..]);
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.AreEqual(2, client.GetProtocolVersion());
    }

    [TestMethod]
    public void AnswersWithABadCrcAreSkipped()
    {
        byte[] broken = Vector("VERSION_RESPONSE");
        broken[^1] ^= 0xFF;

        TestTransport transport = Transport(broken, Vector("VERSION_RESPONSE"));
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.AreEqual(2, client.GetProtocolVersion());
    }

    [TestMethod]
    public void AnswersOfOtherRequestsAreSkipped()
    {
        TestTransport transport = Transport(Vector("SHOW_RESPONSE"), Vector("VERSION_RESPONSE"));
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.AreEqual(2, client.GetProtocolVersion());
    }

    [TestMethod]
    public void ARefusedRequestThrowsOnceAllAreAnswered()
    {
        TestTransport transport = Transport([.. Vector("SET_RESPONSE_OUT_OF_RANGE"), .. Vector("SHOW_RESPONSE")]);
        using FirmwareClient client = new(transport, TIMEOUT);

        client.Post(Vector("SET_REQUEST_OUT_OF_RANGE"));
        client.PostShow();
        FirmwareException exception = Assert.ThrowsExactly<FirmwareException>(client.WaitForAnswers);

        Assert.AreEqual(FirmwareProtocol.TYPE_SET, exception.Type);
        Assert.AreEqual(FirmwareProtocol.STATUS_OUT_OF_RANGE, exception.Status);
        CollectionAssert.AreEqual(Vector("SHOW_REQUEST"), transport.Written[1]);

        // The answer of SHOW was taken with it
        transport.Reads.Enqueue(Vector("SHOW_RESPONSE"));
        client.PostShow();
        client.WaitForAnswers();
        Assert.IsEmpty(transport.Reads);
    }

    [TestMethod]
    public void IdentifyWaitsForNothingElse()
    {
        TestTransport transport = Transport();
        using FirmwareClient client = new(transport, TIMEOUT);

        client.PostShow();

        Assert.ThrowsExactly<InvalidOperationException>(() => client.Identify());
    }

    [TestMethod]
    public void ADeviceThatKeepsSendingSomethingElseTimesOut()
    {
        TestTransport transport = Transport();
        using FirmwareClient client = new(transport, TIMEOUT);

        // Like a GPS or a printer on a serial port, with a SYNC now and then
        transport.Endless = () => [0x24, 0x47, FirmwareProtocol.SYNC, 0x50, 0x0D, 0x0A];

        Assert.ThrowsExactly<TimeoutException>(() => client.GetProtocolVersion());
    }

    [TestMethod]
    public void ASilentDeviceTimesOut()
    {
        TestTransport transport = Transport();
        using FirmwareClient client = new(transport, TIMEOUT);

        Assert.ThrowsExactly<TimeoutException>(() => client.GetProtocolVersion());
    }

    #endregion

    /// <summary>
    /// A transport answering with the bytes it is given.
    /// </summary>
    private sealed class TestTransport : FirmwareTransport
    {
        public List<byte[]> Written { get; } = [];

        /// <summary>
        /// Gets what is read one after another, an empty one is a read that times out.
        /// </summary>
        public Queue<byte[]> Reads { get; } = new();

        /// <summary>
        /// Gets or sets what is read once <see cref="Reads"/> is empty, nothing arrives if it is <c>null</c>.
        /// </summary>
        public Func<byte[]> Endless { get; set; }

        internal override void Write(ReadOnlySpan<byte> data) => Written.Add(data.ToArray());

        internal override int Read(Span<byte> buffer)
        {
            byte[] data = Reads.Count > 0 ? Reads.Dequeue() : Endless?.Invoke() ?? throw new TimeoutException();
            if (data.Length == 0) throw new TimeoutException();

            data.CopyTo(buffer);
            return data.Length;
        }

        public override void Dispose() { }
    }

    /// <summary>
    /// A HID stream answering with the reports it is given.
    /// </summary>
    private sealed class TestHidStream : Stream
    {
        public List<byte[]> Written { get; } = [];

        public Queue<byte[]> Reads { get; } = new();

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            byte[] report = Reads.Count > 0 ? Reads.Dequeue() : throw new TimeoutException();
            int length = Math.Min(report.Length, count);
            Array.Copy(report, 0, buffer, offset, length);
            return length;
        }

        public override void Write(byte[] buffer, int offset, int count) => Written.Add(buffer[offset..(offset + count)]);

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
