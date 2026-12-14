using System.Collections.Frozen;
using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.Devices.CoolerMaster.Helper;

namespace RGB.NET.Devices.CoolerMaster;

/// <summary>
/// Contains the positions of the LEDs of CoolerMaster mice in the color matrix of the SDK.
/// </summary>
internal static class CoolerMasterMouseLedMappings
{
    #region Properties & Fields

    private static readonly Dictionary<LedId, (int row, int column)> MasterMouseL = new()
                                                                                    {
                                                                                        { LedId.Mouse1, (0, 0) },
                                                                                        { LedId.Mouse2, (0, 1) },
                                                                                        { LedId.Mouse3, (0, 2) },
                                                                                        { LedId.Mouse4, (0, 3) }
                                                                                    };

    private static readonly Dictionary<LedId, (int row, int column)> MasterMouseS = new()
                                                                                    {
                                                                                        { LedId.Mouse1, (0, 0) },
                                                                                        { LedId.Mouse2, (0, 1) }
                                                                                    };

    private static readonly Dictionary<LedId, (int row, int column)> MM5xx = new()
                                                                             {
                                                                                 { LedId.Mouse1, (0, 0) },
                                                                                 { LedId.Mouse2, (0, 1) },
                                                                                 { LedId.Mouse3, (0, 2) }
                                                                             };

    private static readonly Dictionary<LedId, (int row, int column)> MM830 = new()
                                                                             {
                                                                                 { LedId.Mouse1, (0, 0) },
                                                                                 { LedId.Mouse2, (0, 1) },
                                                                                 { LedId.Mouse3, (0, 2) },
                                                                                 { LedId.Mouse4, (0, 3) },
                                                                                 { LedId.Mouse5, (0, 4) },
                                                                                 { LedId.Mouse6, (0, 5) },
                                                                                 { LedId.Mouse7, (0, 6) },
                                                                                 { LedId.Mouse8, (0, 7) },
                                                                                 { LedId.Mouse9, (0, 8) },
                                                                                 { LedId.Mouse10, (0, 9) }
                                                                             };

    private static readonly FrozenDictionary<CoolerMasterDevicesIndexes, LedMapping<(int row, int column)>> MAPPINGS =
        LedMappingHelper.Create<CoolerMasterDevicesIndexes>(
        [
            (CoolerMasterDevicesIndexes.MasterMouse_L, MasterMouseL),
            (CoolerMasterDevicesIndexes.MasterMouse_S, MasterMouseS),
            (CoolerMasterDevicesIndexes.MM520, MM5xx),
            (CoolerMasterDevicesIndexes.MM530, MM5xx),
            (CoolerMasterDevicesIndexes.MM830, MM830)
        ]);

    #endregion

    #region Methods

    /// <summary>
    /// Gets the mapping of the specified mouse.
    /// </summary>
    /// <param name="deviceIndex">The index of the mouse.</param>
    /// <returns>The frozen mapping, <c>null</c> if there is none for the mouse.</returns>
    internal static LedMapping<(int row, int column)>? Get(CoolerMasterDevicesIndexes deviceIndex) => MAPPINGS.GetValueOrDefault(deviceIndex);

    #endregion
}
