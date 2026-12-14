#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Msi.Native;

/// <summary>
/// OLE: the header of a SAFEARRAY. Only arrays with one dimension are read, so only the first bound is declared.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct _SafeArray
{
    #region Constants

    /// <summary>
    /// OLE: the array contains BSTRs.
    /// </summary>
    internal const ushort FADF_BSTR = 0x0100;

    #endregion

    #region Properties & Fields

    internal ushort cDims;
    internal ushort fFeatures;
    internal uint cbElements;
    internal uint cLocks;
    internal void* pvData;
    internal _SafeArrayBound rgsabound;

    #endregion

    #region Methods

    /// <summary>
    /// Reads the strings of the specified array. The array stays owned by the caller.
    /// </summary>
    /// <param name="array">The array, <c>null</c> is read as an empty array.</param>
    /// <returns>The strings, a null BSTR is an empty string.</returns>
    /// <exception cref="InvalidOperationException">The array has more than one dimension or does not contain BSTRs.</exception>
    internal static ImmutableArray<string> ReadStrings(_SafeArray* array)
    {
        if (array == null) return [];
        if ((array->cDims != 1) || ((array->fFeatures & FADF_BSTR) == 0))
            throw new InvalidOperationException("The MSI-SDK returned an array that does not contain strings.");

        int count = (int)array->rgsabound.cElements;
        nint* items = (nint*)array->pvData;

        ImmutableArray<string>.Builder strings = ImmutableArray.CreateBuilder<string>(count);
        for (int i = 0; i < count; i++)
            strings.Add(items[i] == 0 ? string.Empty : Marshal.PtrToStringBSTR(items[i]));

        return strings.MoveToImmutable();
    }

    #endregion
}

/// <summary>
/// OLE: a bound of a SAFEARRAY.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct _SafeArrayBound
{
    internal uint cElements;
    internal int lLbound;
}
