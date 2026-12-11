using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class NativeSdkDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan STEP = TimeSpan.FromSeconds(1);

    #endregion

    #region Helper

    private static NativeSdkProviderOptions Options(FakeTimeProvider time) => new() { TimeProvider = time };

    private static NativeLibraryCandidates Missing => new(Path.Combine(AppContext.BaseDirectory, "RGBNET_missing.dll"));

    #endregion

    #region Tests

    [TestMethod]
    public async Task TheLibraryIsLoadedBeforeConnecting()
    {
        (string path, string export) = TestNativeLibrary.Get();
        await using TestNativeProvider provider = new(Options(new FakeTimeProvider()), new NativeLibraryCandidates(path), export) { Present = [new("a")] };

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(path, provider.ConnectedLibrary.Path);
        Assert.AreNotEqual(0, provider.ConnectedExport);
        Assert.AreSame(provider.ConnectedLibrary, provider.CurrentLibrary);
    }

    [TestMethod]
    public async Task TheLibraryIsFreedAfterStop()
    {
        (string path, string export) = TestNativeLibrary.Get();
        await using TestNativeProvider provider = new(Options(new FakeTimeProvider()), new NativeLibraryCandidates(path), export) { Present = [new("a")] };
        await provider.StartAsync();

        await provider.StopAsync();

        CollectionAssert.AreEqual(new[] { "connect", "dispose a", "disconnect (loaded)" }, provider.Calls.ToArray());
        Assert.IsTrue(provider.ConnectedLibrary.IsClosed);
        Assert.ThrowsExactly<InvalidOperationException>(() => provider.CurrentLibrary);
    }

    [TestMethod]
    public async Task TheLibraryIsFreedOnDispose()
    {
        (string path, string export) = TestNativeLibrary.Get();
        TestNativeProvider provider = new(Options(new FakeTimeProvider()), new NativeLibraryCandidates(path), export);
        await provider.StartAsync();

        await provider.DisposeAsync();

        Assert.IsTrue(provider.ConnectedLibrary.IsClosed);
    }
    [TestMethod]
    public async Task TheLibraryStaysLoadedIfItIsntFreedOnStop()
    {
        (string path, string export) = TestNativeLibrary.Get();
        await using TestNativeProvider provider = new(Options(new FakeTimeProvider()), new NativeLibraryCandidates(path), export) { Present = [new("a")], FreesLibrary = false };
        await provider.StartAsync();
        nint handle = provider.ConnectedLibrary.DangerousGetHandle();

        await provider.StopAsync();

        Assert.IsTrue(provider.ConnectedLibrary.IsClosed);
        Assert.ThrowsExactly<InvalidOperationException>(() => provider.CurrentLibrary);
        Assert.IsTrue(NativeLibrary.TryGetExport(handle, export, out _));
    }


    [TestMethod]
    public async Task TheLibraryStaysLoadedWhileTheSessionReconnects()
    {
        FakeTimeProvider time = new();
        (string path, string export) = TestNativeLibrary.Get();
        await using TestNativeProvider provider = new(Options(time), new NativeLibraryCandidates(path), export) { Present = [new("a")] };
        await provider.StartAsync();
        NativeLibraryHandle library = provider.ConnectedLibrary;

        provider.LoseSession();
        await TestTime.AdvanceUntilAsync(time, STEP, () => (provider.ConnectCount == 2) && (provider.State == ProviderState.Ready));

        Assert.AreSame(library, provider.ConnectedLibrary);
        Assert.IsFalse(library.IsClosed);
        Assert.Contains("disconnect (loaded)", provider.Calls);
    }

    [TestMethod]
    public async Task TheLibraryIsLoadedAgainBeforeAReconnectIfTheProviderWantsIt()
    {
        FakeTimeProvider time = new();
        (string path, string export) = TestNativeLibrary.Get();
        await using TestNativeProvider provider = new(Options(time), new NativeLibraryCandidates(path), export) { Present = [new("a")], ReloadsLibrary = true };
        await provider.StartAsync();
        NativeLibraryHandle first = provider.ConnectedLibrary;

        provider.LoseSession();
        await TestTime.AdvanceUntilAsync(time, STEP, () => (provider.ConnectCount == 2) && (provider.State == ProviderState.Ready));

        // The disconnect still has the old one
        Assert.Contains("disconnect (loaded)", provider.Calls);
        Assert.IsTrue(first.IsClosed);
        Assert.AreNotSame(first, provider.ConnectedLibrary);
        Assert.IsFalse(provider.ConnectedLibrary.IsClosed);
    }

    [TestMethod]
    public async Task AMissingLibraryMakesTheProviderUnavailable()
    {
        await using TestNativeProvider provider = new(Options(new FakeTimeProvider()), Missing, "Export");

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        ProviderProblem problem = result.Problems.Single();
        Assert.AreEqual(ProviderProblemKind.SdkNotFound, problem.Kind);
        Assert.IsInstanceOfType<DllNotFoundException>(problem.Exception);
        Assert.AreEqual(0, provider.ConnectCount);
        Assert.ThrowsExactly<InvalidOperationException>(() => provider.CurrentLibrary);
    }

    [TestMethod]
    public async Task LoadingIsRetriedUntilTheLibraryIsFound()
    {
        FakeTimeProvider time = new();
        (string path, string export) = TestNativeLibrary.Get();
        await using TestNativeProvider provider = new(Options(time), Missing, export) { Present = [new("a")] };
        await provider.StartAsync();
        Assert.AreEqual(ProviderState.Unavailable, provider.State);

        provider.Candidates = new NativeLibraryCandidates(path);
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.State == ProviderState.Ready);

        Assert.AreEqual(1, provider.ConnectCount);
        Assert.AreEqual(path, provider.ConnectedLibrary.Path);
    }

    [TestMethod]
    public async Task ARestartLoadsTheLibraryAgain()
    {
        (string path, string export) = TestNativeLibrary.Get();
        await using TestNativeProvider provider = new(Options(new FakeTimeProvider()), new NativeLibraryCandidates(path), export) { Present = [new("a")] };
        await provider.StartAsync();
        NativeLibraryHandle first = provider.ConnectedLibrary;
        await provider.StopAsync();

        await provider.StartAsync();

        Assert.AreNotSame(first, provider.ConnectedLibrary);
        Assert.IsFalse(provider.ConnectedLibrary.IsClosed);
        Assert.AreEqual(ProviderState.Ready, provider.State);
    }

    [TestMethod]
    public async Task TheSearchPathsOfTheOptionsAreProbedAndCopied()
    {
        (string path, string export) = TestNativeLibrary.Get();
        NativeSdkProviderOptions options = Options(new FakeTimeProvider());
        options.LibrarySearchPaths.Add(Path.GetDirectoryName(path));
        await using TestNativeProvider provider = new(options, new NativeLibraryCandidates($"x64/{Path.GetFileName(path)}"), export);
        options.LibrarySearchPaths.Clear();

        await provider.StartAsync();

        Assert.AreEqual(path, provider.ConnectedLibrary.Path);
    }

    [TestMethod]
    public void SearchPathsCantBeNull()
        => Assert.ThrowsExactly<ArgumentException>(() => new TestNativeProvider(new NativeSdkProviderOptions { LibrarySearchPaths = null }, Missing, "Export"));

    #endregion

    private sealed class TestNativeProvider(NativeSdkProviderOptions options, NativeLibraryCandidates candidates, string export)
        : NativeSdkDeviceProvider<NativeSdkProviderOptions, TestDescriptor>("Test", options)
    {
        public ConcurrentQueue<string> Calls { get; } = new();
        public ImmutableArray<TestDescriptor> Present { get; set; } = [];
        public NativeLibraryCandidates Candidates { get; set; } = candidates;
        public bool FreesLibrary { get; init; } = true;
        public bool ReloadsLibrary { get; init; }
        public NativeLibraryHandle ConnectedLibrary { get; private set; }
        public nint ConnectedExport { get; private set; }

        public int ConnectCount => Calls.Count(x => x == "connect");
        public NativeLibraryHandle CurrentLibrary => Library;

        protected override NativeLibraryCandidates LibraryCandidates => Candidates;

        protected override bool FreeLibraryOnStop => FreesLibrary;

        protected override bool ReloadLibraryOnReconnect => ReloadsLibrary;

        protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
        {
            Calls.Enqueue("connect");
            ConnectedLibrary = Library;
            ConnectedExport = Library.GetExport(export);
            return ValueTask.CompletedTask;
        }

        protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
        {
            Calls.Enqueue(Library.IsClosed ? "disconnect (freed)" : "disconnect (loaded)");
            return ValueTask.CompletedTask;
        }

        protected override IDeviceWatcher<TestDescriptor> CreateWatcher() => new ChannelWatcher<TestDescriptor>(_ => ValueTask.FromResult(Present));

        protected override RGBDevice CreateDevice(TestDescriptor descriptor)
        {
            TestDevice device = TestDevice.CreateForProvider(descriptor.Id, GetDeviceName(descriptor), GetUpdateLoop());
            device.TestQueue.Disposed = () => Calls.Enqueue($"dispose {descriptor.Key}");
            return device;
        }

        public void LoseSession() => ReportSessionLost();
    }
}
