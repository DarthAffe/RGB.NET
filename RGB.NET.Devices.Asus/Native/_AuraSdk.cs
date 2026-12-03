#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Creates the AuraSdk class of the Aura SDK.
/// </summary>
/// <remarks>
/// The source generated COM doesn't marshal between apartments like the built-in one did, so the SDK has to be created and used in the multithreaded apartment.
/// </remarks>
internal static unsafe partial class _AuraSdk
{
    #region Constants

    private const string LIBRARY = "ole32.dll";

    private const uint CLSCTX_SERVER = 0x17; // in-process, local and remote servers like the built-in COM uses

    private static readonly Guid CLSID_AURA_SDK = new("05921124-5057-483E-A037-E9497B523590");
    private static readonly Guid IID_IUNKNOWN = new("00000000-0000-0000-C000-000000000046");

    #endregion

    #region Methods

    /// <summary>
    /// Creates the SDK.
    /// </summary>
    /// <returns>The SDK.</returns>
    /// <exception cref="COMException">The SDK isn't installed or the Aura service isn't running.</exception>
    /// <exception cref="InvalidCastException">The installed SDK is too old to hand the control back.</exception>
    internal static IAuraSdk2 Create()
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(CLSID_AURA_SDK, 0, CLSCTX_SERVER, IID_IUNKNOWN, out nint instance));

        try
        {
            // the cast asks the SDK for the interface, like the cast of the built-in COM did
            return (IAuraSdk2)ComInterfaceMarshaller<object>.ConvertToManaged((void*)instance)!;
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    [LibraryImport(LIBRARY)]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint clsContext, in Guid iid, out nint instance);

    #endregion
}
