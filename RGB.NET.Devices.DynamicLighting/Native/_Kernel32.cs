#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace RGB.NET.Devices.DynamicLighting.Native;

/// <summary>
/// Contains the file functions of kernel32 the pipe of the proxy is opened, read and written with.
/// </summary>
internal static unsafe partial class _Kernel32
{
    #region Constants

    private const string LIBRARY = "kernel32.dll";

    internal const uint GENERIC_READ = 0x80000000;
    internal const uint GENERIC_WRITE = 0x40000000;
    internal const uint OPEN_EXISTING = 3;
    internal const uint FILE_FLAG_OVERLAPPED = 0x40000000;

    // The proxy may only identify the client, not act as it
    internal const uint SECURITY_SQOS_PRESENT = 0x00100000;
    internal const uint SECURITY_IDENTIFICATION = 0x00010000;

    internal const int ERROR_FILE_NOT_FOUND = 2;
    internal const int ERROR_BROKEN_PIPE = 109;
    internal const int ERROR_PIPE_BUSY = 231;
    internal const int ERROR_PIPE_NOT_CONNECTED = 233;
    internal const int WAIT_TIMEOUT = 258;
    internal const int ERROR_IO_PENDING = 997;

    #endregion

    #region Methods

    [LibraryImport(LIBRARY, EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, nint securityAttributes, uint creationDisposition, uint flagsAndAttributes, nint templateFile);

    [LibraryImport(LIBRARY, EntryPoint = "WaitNamedPipeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool WaitNamedPipe(string name, uint timeout);

    [LibraryImport(LIBRARY, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ReadFile(SafeFileHandle file, byte* buffer, int numberOfBytesToRead, int* numberOfBytesRead, NativeOverlapped* overlapped);

    [LibraryImport(LIBRARY, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool WriteFile(SafeFileHandle file, byte* buffer, int numberOfBytesToWrite, int* numberOfBytesWritten, NativeOverlapped* overlapped);

    [LibraryImport(LIBRARY, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetOverlappedResult(SafeFileHandle file, NativeOverlapped* overlapped, out int numberOfBytesTransferred, [MarshalAs(UnmanagedType.Bool)] bool wait);

    [LibraryImport(LIBRARY, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetOverlappedResultEx(SafeFileHandle file, NativeOverlapped* overlapped, out int numberOfBytesTransferred, uint milliseconds,
                                                       [MarshalAs(UnmanagedType.Bool)] bool alertable);

    [LibraryImport(LIBRARY, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CancelIoEx(SafeFileHandle file, NativeOverlapped* overlapped);

    [LibraryImport(LIBRARY)]
    internal static partial nint LocalFree(nint memory);

    #endregion
}
