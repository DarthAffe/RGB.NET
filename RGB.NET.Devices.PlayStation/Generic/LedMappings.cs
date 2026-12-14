using RGB.NET.Core;

namespace RGB.NET.Devices.PlayStation;

/// <summary>
/// Contains mappings for <see cref="LedId"/> to the LEDs of the controllers.
/// </summary>
public static class LedMappings
{
    #region Properties & Fields

    /// <summary>
    /// Gets the mapping for the DualShock 4, its lightbar.
    /// </summary>
    public static LedMapping<int> DualShock4 { get; } = new LedMapping<int>
    {
        [LedId.GameController1] = 0,
    }.Freeze();

    /// <summary>
    /// Gets the mapping for the DualSense and DualSense Edge, the lightbar and the player LEDs from left to right.
    /// </summary>
    /// <remarks>
    /// The player LEDs only turn on or off, any color that is not black turns them on.
    /// </remarks>
    public static LedMapping<int> DualSense { get; } = new LedMapping<int>
    {
        [LedId.GameController1] = 0,
        [LedId.GameController2] = 1,
        [LedId.GameController3] = 2,
        [LedId.GameController4] = 3,
        [LedId.GameController5] = 4,
        [LedId.GameController6] = 5,
    }.Freeze();

    #endregion

    #region Methods

    /// <summary>
    /// Gets the mapping of the specified controller.
    /// </summary>
    /// <param name="controllerType">The type of the controller.</param>
    /// <returns>The mapping.</returns>
    public static LedMapping<int> Get(PlayStationControllerType controllerType)
        => controllerType == PlayStationControllerType.DualShock4 ? DualShock4 : DualSense;

    #endregion
}
