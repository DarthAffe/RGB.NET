#pragma warning disable 649 // Field 'x' is never assigned
#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Corsair.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// iCUE-SDK: a union of all property data types
/// </summary>
[StructLayout(LayoutKind.Explicit)]
internal unsafe struct _CorsairDataValue
{
    #region Properties & Fields

    /// <summary>
    /// iCUE-SDK: actual property value if it’s type is CPDT_Boolean
    /// </summary>
    [FieldOffset(0)]
    internal byte boolean;

    /// <summary>
    /// iCUE-SDK: actual property value if it’s type is CPDT_Int32
    /// </summary>
    [FieldOffset(0)]
    internal int int32;

    /// <summary>
    /// iCUE-SDK: actual property value if it’s type is CPDT_Float64
    /// </summary>
    [FieldOffset(0)]
    internal double float64;

    /// <summary>
    /// iCUE-SDK: actual property value if it’s type is CPDT_String
    /// </summary>
    [FieldOffset(0)]
    internal byte* @string;

    /// <summary>
    /// iCUE-SDK: actual property value if it’s type is one of the array types
    /// </summary>
    [FieldOffset(0)]
    internal CorsairDataTypeArray array;

    #endregion

    #region Data Types

    /// <summary>
    /// iCUE: represents an array of values
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CorsairDataTypeArray
    {
        /// <summary>
        /// iCUE: the values
        /// </summary>
        internal void* items;

        /// <summary>
        /// iCUE: number of items array elements
        /// </summary>
        internal uint count;
    }

    #endregion
}
