using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class NativeSdkLoaderTest
{
    #region Constants

    private const string ENVIRONMENT_VARIABLE = "RGBNET_TEST_NATIVE_SDK_DIR";

    private static readonly string[] LIBC_PATHS = ["/lib/x86_64-linux-gnu/libc.so.6", "/lib/aarch64-linux-gnu/libc.so.6", "/lib64/libc.so.6", "/usr/lib64/libc.so.6", "/usr/lib/libc.so.6"];

    #endregion

    #region Properties & Fields

    private string _root;

    #endregion

    #region Setup

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), $"RGB.NET.Core.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        Environment.SetEnvironmentVariable(ENVIRONMENT_VARIABLE, null);
        Directory.Delete(_root, true);
    }

    #endregion

    #region Helper

    /// <summary>
    /// Gets a library every test machine has, standing in for a vendor SDK.
    /// </summary>
    private static (string Path, string Export) GetSystemLibrary()
    {
        if (OperatingSystem.IsWindows())
            return (Path.Combine(Environment.SystemDirectory, "kernel32.dll"), "GetCurrentProcessId");

        if (OperatingSystem.IsLinux())
        {
            string libc = LIBC_PATHS.FirstOrDefault(File.Exists);
            if (libc != null)
                return (libc, "getpid");
        }

        Assert.Inconclusive("There is no known system library on this platform.");
        return default;
    }

    private string WriteBrokenLibrary(string name)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, "This is not a native library.");
        return path;
    }

    #endregion

    #region Tests

    [TestMethod]
    public void CandidatesAreFilteredByPlatformAndArchitecture()
    {
        NativeLibraryCandidates candidates = new NativeLibraryCandidates("any.dll")
                                             .With(OSPlatform.Windows, "windows.dll")
                                             .With(OSPlatform.Windows, Architecture.X64, "windows-x64.dll")
                                             .With(OSPlatform.Windows, Architecture.X86, "windows-x86.dll")
                                             .With(OSPlatform.Linux, "linux.so");

        CollectionAssert.AreEqual(new[] { "any.dll", "windows.dll", "windows-x64.dll" }, candidates.GetPaths(p => p == OSPlatform.Windows, Architecture.X64).ToArray());
        CollectionAssert.AreEqual(new[] { "any.dll", "windows.dll", "windows-x86.dll" }, candidates.GetPaths(p => p == OSPlatform.Windows, Architecture.X86).ToArray());
        CollectionAssert.AreEqual(new[] { "any.dll", "linux.so" }, candidates.GetPaths(p => p == OSPlatform.Linux, Architecture.Arm64).ToArray());
    }

    [TestMethod]
    public void WithKeepsTheOriginalCandidates()
    {
        NativeLibraryCandidates candidates = new("a.dll");

        NativeLibraryCandidates extended = candidates.With(OSPlatform.Windows, "b.dll");

        CollectionAssert.AreEqual(new[] { "a.dll" }, candidates.GetPaths(_ => true, Architecture.X64).ToArray());
        CollectionAssert.AreEqual(new[] { "a.dll", "b.dll" }, extended.GetPaths(_ => true, Architecture.X64).ToArray());
    }

    [TestMethod]
    public void EmptyCandidatePathsThrow()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new NativeLibraryCandidates(" "));
        Assert.ThrowsExactly<ArgumentException>(() => new NativeLibraryCandidates().With(OSPlatform.Windows, ""));
    }

    [TestMethod]
    public void SearchPathsAreProbedBeforeTheCandidates()
    {
        string file = WriteBrokenLibrary("custom.dll");
        string directory = Path.Combine(_root, "sdk");
        Environment.SetEnvironmentVariable(ENVIRONMENT_VARIABLE, _root);

        string[] paths = [.. NativeSdkLoader.GetProbePaths(["x64/a.dll", $"%{ENVIRONMENT_VARIABLE}%/b.dll"], [directory, file])];

        CollectionAssert.AreEqual(new[]
                                  {
                                      Path.Combine(directory, "a.dll"),
                                      Path.Combine(directory, "b.dll"),
                                      file,
                                      Path.GetFullPath("x64/a.dll", AppContext.BaseDirectory),
                                      Path.GetFullPath(Path.Combine(_root, "b.dll"))
                                  }, paths);
    }

    [TestMethod]
    public void ProbePathsAreDistinct()
    {
        string[] paths = [.. NativeSdkLoader.GetProbePaths(["a.dll", "a.dll"], [AppContext.BaseDirectory, "", AppContext.BaseDirectory])];

        CollectionAssert.AreEqual(new[] { Path.Combine(AppContext.BaseDirectory, "a.dll") }, paths);
    }

    [TestMethod]
    public void LoadsTheLibraryAndItsExports()
    {
        (string path, string export) = GetSystemLibrary();

        using NativeLibraryHandle library = NativeSdkLoader.Load(new NativeLibraryCandidates(Path.Combine(_root, "missing.dll"), path));

        Assert.AreEqual(path, library.Path);
        Assert.IsFalse(library.IsInvalid);
        Assert.AreNotEqual(0, library.GetExport(export));
        Assert.IsFalse(library.TryGetExport("RGBNET_DoesNotExist", out nint address));
        Assert.AreEqual(0, address);
        Assert.ThrowsExactly<EntryPointNotFoundException>(() => library.GetExport("RGBNET_DoesNotExist"));
    }

    [TestMethod]
    public void LoadsTheLibraryFromASearchPathDirectory()
    {
        (string path, string export) = GetSystemLibrary();

        using NativeLibraryHandle library = NativeSdkLoader.Load(new NativeLibraryCandidates($"x64/{Path.GetFileName(path)}"), [_root, Path.GetDirectoryName(path)]);

        Assert.AreEqual(path, library.Path);
        Assert.AreNotEqual(0, library.GetExport(export));
    }

    [TestMethod]
    public void FilesThatCantBeLoadedAreSkipped()
    {
        (string path, _) = GetSystemLibrary();
        string broken = WriteBrokenLibrary("broken.dll");

        using NativeLibraryHandle library = NativeSdkLoader.Load(new NativeLibraryCandidates(path), [broken]);

        Assert.AreEqual(path, library.Path);
    }

    [TestMethod]
    public void ThrowsIfNothingCanBeLoaded()
    {
        string missing = Path.Combine(_root, "missing.dll");
        string broken = WriteBrokenLibrary("broken.dll");

        DllNotFoundException exception = Assert.ThrowsExactly<DllNotFoundException>(() => NativeSdkLoader.Load(new NativeLibraryCandidates(missing, broken)));

        StringAssert.Contains(exception.Message, missing);
        StringAssert.Contains(exception.Message, broken);
        Assert.IsNotNull(exception.InnerException);
    }

    [TestMethod]
    public void ThrowsIfThereIsNoCandidateForThePlatform()
    {
        DllNotFoundException exception = Assert.ThrowsExactly<DllNotFoundException>(() => NativeSdkLoader.Load(new NativeLibraryCandidates().With(OSPlatform.Create("RGBNET"), "a.dll")));

        Assert.IsNull(exception.InnerException);
    }

    [TestMethod]
    public void DisposeFreesTheLibrary()
    {
        (string path, string export) = GetSystemLibrary();
        NativeLibraryHandle library = NativeSdkLoader.Load(new NativeLibraryCandidates(path));

        library.Dispose();

        Assert.IsTrue(library.IsClosed);
        Assert.ThrowsExactly<ObjectDisposedException>(() => library.GetExport(export));
    }

    #endregion
}
