#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// The IDispatch-interface all interfaces of the Aura SDK are based on.
/// </summary>
/// <remarks>
/// The interfaces are dual and only called early bound, the members of IDispatch only keep their slots in the vtable.
/// </remarks>
[GeneratedComInterface]
[Guid("00020400-0000-0000-C000-000000000046")]
internal partial interface IDispatch
{
    void GetTypeInfoCount(out uint count);

    void GetTypeInfo(uint index, uint lcid, out nint typeInfo);

    void GetIDsOfNames(in Guid iid, nint names, uint count, uint lcid, nint dispIds);

    void Invoke(int dispId, in Guid iid, uint lcid, ushort flags, nint parameters, nint result, nint exceptionInfo, nint argumentError);
}
