#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RGB.NET.Devices.DynamicLighting.Native;

/// <summary>
/// Contains the security functions of advapi32 the owner of the pipe of the proxy is read with.
/// </summary>
internal static unsafe partial class _Advapi32
{
    #region Constants

    private const string LIBRARY = "advapi32.dll";

    internal const int SE_KERNEL_OBJECT = 6;
    internal const uint OWNER_SECURITY_INFORMATION = 0x00000001;

    #endregion

    #region Methods

    // Returns the error code (0 on success), the descriptor has to be freed with LocalFree
    [LibraryImport(LIBRARY)]
    internal static partial int GetSecurityInfo(SafeFileHandle handle, int objectType, uint securityInfo, nint* owner, nint* group, nint* dacl, nint* sacl, nint* securityDescriptor);

    #endregion
}
