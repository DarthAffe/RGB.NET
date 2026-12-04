using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using RGB.NET.Devices.PlayStation.Native;

namespace RGB.NET.Devices.PlayStation;

/// <summary>
/// Represents a handle writing reports to a controller without overlapped I/O.
/// </summary>
/// <remarks>
/// HidSharp writes overlapped. Against the USB driver of the controllers every write after the first one fails that way, so the lightbar freezes.
/// The handle is shared, so it works next to the one of HidSharp and the ones of other applications.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class HidRawWriter : IDisposable
{
    #region Properties & Fields

    private readonly SafeFileHandle _handle;

    #endregion

    #region Constructors

    private HidRawWriter(SafeFileHandle handle)
    {
        this._handle = handle;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens a handle for the controller at the specified device path.
    /// </summary>
    /// <param name="devicePath">The device path of the controller.</param>
    /// <param name="errorCode">The Win32 error if it cannot be opened.</param>
    /// <returns>The writer, <c>null</c> if the handle cannot be opened.</returns>
    internal static HidRawWriter? TryOpen(string devicePath, out int errorCode)
    {
        SafeFileHandle handle = _Kernel32.CreateFile(devicePath, _Kernel32.GENERIC_WRITE, _Kernel32.FILE_SHARE_READ | _Kernel32.FILE_SHARE_WRITE, 0, _Kernel32.OPEN_EXISTING, 0, 0);
        if (handle.IsInvalid)
        {
            errorCode = Marshal.GetLastPInvokeError();
            handle.Dispose();
            return null;
        }

        errorCode = 0;
        return new HidRawWriter(handle);
    }

    /// <summary>
    /// Writes the specified report.
    /// </summary>
    /// <param name="report">The report, starting with the report id.</param>
    /// <exception cref="IOException">The report cannot be written.</exception>
    internal unsafe void Write(ReadOnlySpan<byte> report)
    {
        fixed (byte* data = report)
            if (!_Kernel32.WriteFile(_handle, data, (uint)report.Length, out _, 0))
                throw new IOException($"Failed to write the report (ErrorCode: {Marshal.GetLastPInvokeError()}).");
    }

    /// <inheritdoc />
    public void Dispose() => _handle.Dispose();

    #endregion
}
