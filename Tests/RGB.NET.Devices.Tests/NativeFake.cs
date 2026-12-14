using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// A fake of a native SDK from Tests/NativeFakes. The provider loads it like the SDK, the tests load it as well to control it.
/// Holding it loaded keeps its state while the provider frees its own handle.
/// </summary>
internal abstract unsafe class NativeFake : IDisposable
{
    #region Constants

    private const int RTLD_LAZY = 0x1;
    private const int RTLD_NOLOAD_LINUX = 0x4;
    private const int RTLD_NOLOAD_MACOS = 0x10;

    #endregion

    #region Properties & Fields

    private nint _library;

    /// <summary>
    /// Gets the full path of the fake, it is passed to the provider as search path.
    /// </summary>
    public string Path { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Loads the specified fake.
    /// </summary>
    /// <param name="name">The file name of the fake without extension.</param>
    /// <exception cref="AssertInconclusiveException">The fake is not built.</exception>
    protected NativeFake(string name)
    {
        string extension = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
        Path = System.IO.Path.Combine(AppContext.BaseDirectory, "NativeFakes", name + extension);
        if (!File.Exists(Path)) Assert.Inconclusive($"The fake '{name}' is not built, it needs cmake and a C++ compiler.");

        _library = NativeLibrary.Load(Path);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the address of the specified function of the fake.
    /// </summary>
    protected nint GetExport(string name) => NativeLibrary.GetExport(_library, name);

    /// <summary>
    /// Makes the fake forget everything. It is called while no provider uses it.
    /// </summary>
    protected abstract void Reset();

    /// <summary>
    /// Frees the handle of the tests and checks whether the fake is unloaded, so nobody else holds it anymore.
    /// It is for SDKs without a disconnect, where freeing the library is the only release. The fake cannot be controlled afterwards.
    /// </summary>
    public bool FreeAndCheckUnloaded()
    {
        if (_library != 0)
        {
            NativeLibrary.Free(_library);
            _library = 0;
        }

        return !IsLoaded();
    }

    private bool IsLoaded()
    {
        if (OperatingSystem.IsWindows())
            fixed (char* path = Path)
                return GetModuleHandleW(path) != 0;

        fixed (byte* path = Encoding.UTF8.GetBytes(Path + '\0'))
        {
            // Only finds the library if it is loaded, but counts the handle like a load
            nint handle = dlopen(path, RTLD_LAZY | (OperatingSystem.IsMacOS() ? RTLD_NOLOAD_MACOS : RTLD_NOLOAD_LINUX));
            if (handle == 0) return false;

            _ = dlclose(handle);
            return true;
        }
    }

    public void Dispose()
    {
        if (_library != 0)
        {
            Reset();
            NativeLibrary.Free(_library);
            _library = 0;
        }
        else if (IsLoaded())
        {
            // Someone still holds the fake, the next test would get its state
            _library = NativeLibrary.Load(Path);
            Reset();
            NativeLibrary.Free(_library);
            _library = 0;
        }
    }

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern nint GetModuleHandleW(char* moduleName);

    [DllImport("libc", ExactSpelling = true)]
    private static extern nint dlopen(byte* fileName, int flags);

    [DllImport("libc", ExactSpelling = true)]
    private static extern int dlclose(nint handle);

    #endregion
}
