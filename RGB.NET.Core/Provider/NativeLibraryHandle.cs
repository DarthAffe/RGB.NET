using System;
using System.Runtime.InteropServices;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a loaded native library.
/// </summary>
/// <remarks>
/// Disposing it frees the library. Function pointers taken from it must not be used afterwards.
/// </remarks>
public sealed class NativeLibraryHandle : SafeHandle
{
    #region Properties & Fields

    /// <summary>
    /// Gets the full path of the loaded library.
    /// </summary>
    public string Path { get; }

    /// <inheritdoc />
    public override bool IsInvalid => handle == 0;

    #endregion

    #region Constructors

    internal NativeLibraryHandle(nint handle, string path)
        : base(0, true)
    {
        this.Path = path;

        SetHandle(handle);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the address of the specified export.
    /// </summary>
    /// <param name="name">The name of the export.</param>
    /// <returns>The address of the export.</returns>
    /// <exception cref="EntryPointNotFoundException">The library does not contain the export.</exception>
    /// <exception cref="ObjectDisposedException">The library is freed.</exception>
    public nint GetExport(string name)
        => TryGetExport(name, out nint address) ? address : throw new EntryPointNotFoundException($"The native library '{Path}' does not contain the export '{name}'.");

    /// <summary>
    /// Gets the address of the specified export.
    /// </summary>
    /// <param name="name">The name of the export.</param>
    /// <param name="address">Contains the address of the export if the library contains it.</param>
    /// <returns><c>true</c> if the library contains the export; otherwise <c>false</c>.</returns>
    /// <exception cref="ObjectDisposedException">The library is freed.</exception>
    public bool TryGetExport(string name, out nint address)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        bool added = false;
        try
        {
            DangerousAddRef(ref added);
            return NativeLibrary.TryGetExport(handle, name, out address);
        }
        finally
        {
            if (added)
                DangerousRelease();
        }
    }

    /// <inheritdoc />
    protected override bool ReleaseHandle()
    {
        NativeLibrary.Free(handle);
        return true;
    }

    #endregion
}
