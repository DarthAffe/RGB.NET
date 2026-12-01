using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// A fake of a native SDK from Tests/NativeFakes. The provider loads it like the SDK, the tests load it as well to control it.
/// Holding it loaded keeps its state while the provider frees its own handle.
/// </summary>
internal abstract class NativeFake : IDisposable
{
    #region Properties & Fields

    private readonly nint _library;

    /// <summary>
    /// Gets the full path of the fake, it's passed to the provider as search path.
    /// </summary>
    public string Path { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Loads the specified fake.
    /// </summary>
    /// <param name="name">The file name of the fake without extension.</param>
    /// <exception cref="AssertInconclusiveException">The fake isn't built.</exception>
    protected NativeFake(string name)
    {
        string extension = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
        Path = System.IO.Path.Combine(AppContext.BaseDirectory, "NativeFakes", name + extension);
        if (!File.Exists(Path)) Assert.Inconclusive($"The fake '{name}' isn't built, it needs cmake and a C++ compiler.");

        _library = NativeLibrary.Load(Path);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the address of the specified function of the fake.
    /// </summary>
    protected nint GetExport(string name) => NativeLibrary.GetExport(_library, name);

    /// <summary>
    /// Makes the fake forget everything. It's called while no provider uses it.
    /// </summary>
    protected abstract void Reset();

    public void Dispose()
    {
        Reset();
        NativeLibrary.Free(_library);
    }

    #endregion
}
