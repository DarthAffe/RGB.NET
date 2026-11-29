using System;
using System.Buffers;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.SteelSeries;
using RGB.NET.Devices.SteelSeries.API;

namespace RGB.NET.Devices.Tests.SteelSeries;

[TestClass]
public class SteelSeriesSDKTest
{
    #region Helper

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(2);

    private static async Task<SteelSeriesSDK> ConnectAsync(TestGameSense gameSense, TimeSpan? timeout = null)
    {
        string coreProps = TestGameSense.WriteCoreProps();
        try
        {
            SteelSeriesSDK sdk = new(timeout ?? TIMEOUT, gameSense);
            await sdk.ConnectAsync(coreProps, CancellationToken.None);
            return sdk;
        }
        finally
        {
            File.Delete(coreProps);
        }
    }

    private static string WriteEvent(SteelSeriesDeviceType deviceType, params LedUpdate<SteelSeriesLedId>[] updates)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
            SteelSeriesSDK.WriteEvent(writer, deviceType, updates);

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    #endregion

    #region Tests

    [TestMethod]
    [DataRow("""{"address":"127.0.0.1:51234"}""", "http://127.0.0.1:51234/")]
    [DataRow("""{"address":"http://127.0.0.1:51234"}""", "http://127.0.0.1:51234/")]
    public void TheAddressComesFromTheCoreProps(string coreProps, string address)
        => Assert.AreEqual(new Uri(address), SteelSeriesSDK.GetAddress(Encoding.UTF8.GetBytes(coreProps)));

    [TestMethod]
    [DataRow("")]
    [DataRow("{")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("""{"address":""}""")]
    [DataRow("""{"address":42}""")]
    [DataRow("""{"address":"not an address"}""")]
    public void CorePropsWithoutAnAddressAreRejected(string coreProps)
        => Assert.ThrowsExactly<RGBDeviceException>(() => SteelSeriesSDK.GetAddress(Encoding.UTF8.GetBytes(coreProps)));

    [TestMethod]
    public async Task TheConnectRegistersTheGameAndItsHandler()
    {
        TestGameSense gameSense = new();
        await ConnectAsync(gameSense);

        (Uri uri, string body)[] requests = gameSense.Requests;
        CollectionAssert.AreEqual(new[] { "http://127.0.0.1:51234/game_metadata", "http://127.0.0.1:51234/load_golisp_handlers" }, requests.Select(x => x.uri.AbsoluteUri).ToArray());

        using JsonDocument metadata = JsonDocument.Parse(requests[0].body);
        Assert.AreEqual("RGBNET", metadata.RootElement.GetProperty("game").GetString());
        Assert.AreEqual("RGB.NET", metadata.RootElement.GetProperty("game_display_name").GetString());

        using JsonDocument handler = JsonDocument.Parse(requests[1].body);
        Assert.AreEqual("RGBNET", handler.RootElement.GetProperty("game").GetString());
        Assert.AreEqual(SteelSeriesSDK.HANDLER, handler.RootElement.GetProperty("golisp").GetString());
    }

    [TestMethod]
    public void TheHandlerKnowsAllZonesAndDeviceTypes()
    {
        foreach (SteelSeriesLedId id in Enum.GetValues<SteelSeriesLedId>())
            Assert.Contains($"((\"{id.GetAPIName()}\") {id.GetAPIName()}:)", SteelSeriesSDK.HANDLER);

        Assert.Contains("(add-event-per-key-zone-use \"UPDATELEDS\" \"all\")", SteelSeriesSDK.HANDLER);
        foreach (SteelSeriesDeviceType deviceType in Enum.GetValues<SteelSeriesDeviceType>().Where(x => x != SteelSeriesDeviceType.PerKey))
            Assert.Contains($"(add-event-zone-use-with-specifier \"UPDATELEDS\" \"all\" \"{deviceType.GetAPIName()}\")", SteelSeriesSDK.HANDLER);
    }

    [TestMethod]
    public async Task ARefusedRegistrationFailsTheConnect()
    {
        TestGameSense gameSense = new() { StatusCode = HttpStatusCode.BadRequest };

        RGBDeviceException exception = await Assert.ThrowsExactlyAsync<RGBDeviceException>(() => ConnectAsync(gameSense));
        StringAssert.Contains(exception.Message, "Test");
    }

    [TestMethod]
    public async Task AMissingCorePropsFailsTheConnect()
    {
        SteelSeriesSDK sdk = new(TIMEOUT, new TestGameSense());

        await Assert.ThrowsExactlyAsync<RGBDeviceException>(async () => await sdk.ConnectAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "coreProps.json"), CancellationToken.None));
        Assert.AreEqual(UpdateResult.SessionLost, sdk.SendHeartbeat());
    }

    [TestMethod]
    public void TheEventContainsTheZonesAndTheirColors()
    {
        string json = WriteEvent(SteelSeriesDeviceType.ThreeZone,
                                 new LedUpdate<SteelSeriesLedId>(0, SteelSeriesLedId.ZoneOne, Color.FromRgb(255, 0, 128)),
                                 new LedUpdate<SteelSeriesLedId>(2, SteelSeriesLedId.ZoneThree, Color.FromRgb(1, 2, 3)));

        Assert.AreEqual("""{"game":"RGBNET","event":"UPDATELEDS","data":{"value":"rgb-3-zone","colors":[[255,0,128],[1,2,3]],"zones":["one","three"]}}""", json);
    }

    [TestMethod]
    public void KeysAreSentByTheirName()
    {
        string json = WriteEvent(SteelSeriesDeviceType.PerKey,
                                 new LedUpdate<SteelSeriesLedId>(0, SteelSeriesLedId.Escape, Color.FromRgb(0, 0, 0)),
                                 new LedUpdate<SteelSeriesLedId>(1, SteelSeriesLedId.NonUsBackslash, Color.FromRgb(0, 0, 0)));

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement data = document.RootElement.GetProperty("data");
        Assert.AreEqual("rgb-per-key-zones", data.GetProperty("value").GetString());
        CollectionAssert.AreEqual(new[] { "escape", "non-us-backslash" }, data.GetProperty("zones").EnumerateArray().Select(x => x.GetString()).ToArray());
    }

    [TestMethod]
    public async Task EventsAndHeartbeatsArePosted()
    {
        TestGameSense gameSense = new();
        SteelSeriesSDK sdk = await ConnectAsync(gameSense);

        string json = WriteEvent(SteelSeriesDeviceType.OneZone, new LedUpdate<SteelSeriesLedId>(0, SteelSeriesLedId.ZoneOne, Color.FromRgb(1, 2, 3)));
        Assert.AreEqual(UpdateResult.Ok, sdk.TriggerEvent(Encoding.UTF8.GetBytes(json)));
        Assert.AreEqual(UpdateResult.Ok, sdk.SendHeartbeat());

        (Uri uri, string body)[] requests = gameSense.Requests;
        Assert.AreEqual("/game_event", requests[^2].uri.AbsolutePath);
        Assert.AreEqual(json, requests[^2].body);
        Assert.AreEqual("/game_heartbeat", requests[^1].uri.AbsolutePath);
    }

    [TestMethod]
    public async Task ARefusedEventIsRetried()
    {
        TestGameSense gameSense = new();
        SteelSeriesSDK sdk = await ConnectAsync(gameSense);

        gameSense.StatusCode = HttpStatusCode.BadRequest;
        Assert.AreEqual(UpdateResult.Retry, sdk.SendHeartbeat());
    }

    [TestMethod]
    public async Task AnUnreachableApiLosesTheSession()
    {
        TestGameSense gameSense = new();
        SteelSeriesSDK sdk = await ConnectAsync(gameSense);

        gameSense.Failure = new HttpRequestException("Connection refused", null, HttpStatusCode.ServiceUnavailable);
        Assert.AreEqual(UpdateResult.SessionLost, sdk.SendHeartbeat());
    }

    [TestMethod]
    public async Task ATimedOutEventIsRetried()
    {
        TestGameSense gameSense = new();
        SteelSeriesSDK sdk = await ConnectAsync(gameSense, TimeSpan.FromMilliseconds(100));

        gameSense.IsHanging = true;
        Assert.AreEqual(UpdateResult.Retry, sdk.SendHeartbeat());
    }

    [TestMethod]
    public async Task TheDisconnectStopsTheGame()
    {
        TestGameSense gameSense = new();
        SteelSeriesSDK sdk = await ConnectAsync(gameSense);

        await sdk.DisconnectAsync(CancellationToken.None);

        Assert.AreEqual("/stop_game", gameSense.Requests[^1].Uri.AbsolutePath);
        Assert.AreEqual(UpdateResult.SessionLost, sdk.SendHeartbeat());
    }

    [TestMethod]
    public async Task ALostSessionDisconnectsQuietly()
    {
        TestGameSense gameSense = new();
        SteelSeriesSDK sdk = await ConnectAsync(gameSense);

        gameSense.Failure = new HttpRequestException("Connection refused");
        await sdk.DisconnectAsync(CancellationToken.None);

        // a second disconnect has nothing to stop
        await sdk.DisconnectAsync(CancellationToken.None);
        Assert.HasCount(3, gameSense.Requests);
    }

    #endregion
}
