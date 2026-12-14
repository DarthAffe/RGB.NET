using System.Runtime.CompilerServices;

namespace RGB.NET.Devices.CoolerMaster.Native;

/// <summary>
/// Represents the colors of all keys of a device, row by row. The SDK takes it by value.
/// </summary>
// ReSharper disable once InconsistentNaming
[InlineArray(ROWS * COLUMNS)]
internal struct _CoolerMasterColorMatrix
{
    #region Constants

    internal const int ROWS = 8;
    internal const int COLUMNS = 24;

    #endregion

    #region Properties & Fields

    private _CoolerMasterKeyColor _element;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the index of the key at the specified position.
    /// </summary>
    /// <param name="row">The row of the key.</param>
    /// <param name="column">The column of the key.</param>
    /// <returns>The index, -1 if the position is outside the matrix.</returns>
    internal static int GetIndex(int row, int column)
        => (row is >= 0 and < ROWS) && (column is >= 0 and < COLUMNS) ? (row * COLUMNS) + column : -1;

    #endregion
}
