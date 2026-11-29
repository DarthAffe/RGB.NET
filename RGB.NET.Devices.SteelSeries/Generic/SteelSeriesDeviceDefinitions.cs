using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.SteelSeries;

/// <summary>
/// Contains the HID-definitions for SteelSeries-devices.
/// </summary>
public static class SteelSeriesDeviceDefinitions
{
    #region Constants

    /// <summary>
    /// The HID vendor id of SteelSeries.
    /// </summary>
    public const int VENDOR_ID = 0x1038;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the definitions of all known SteelSeries-devices.
    /// </summary>
    public static HidDeviceDefinitions<SteelSeriesDeviceData> Default { get; } = new(
    [
        // Mice
        new(VENDOR_ID, 0x1836, RGBDeviceType.Mouse, "Aerox 3", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x183A, RGBDeviceType.Mouse, "Aerox 3 Wireless", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1858, RGBDeviceType.Mouse, "Aerox 9 Wireless", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1702, RGBDeviceType.Mouse, "Rival 100", new(LedMappings.MouseOneZone, SteelSeriesDeviceType.OneZone)),
        new(VENDOR_ID, 0x1814, RGBDeviceType.Mouse, "Rival 105", new(LedMappings.MouseOneZone, SteelSeriesDeviceType.OneZone)),
        new(VENDOR_ID, 0x1816, RGBDeviceType.Mouse, "Rival 106", new(LedMappings.MouseOneZone, SteelSeriesDeviceType.OneZone)),
        new(VENDOR_ID, 0x1729, RGBDeviceType.Mouse, "Rival 110", new(LedMappings.MouseOneZone, SteelSeriesDeviceType.OneZone)),
        new(VENDOR_ID, 0x0472, RGBDeviceType.Mouse, "Rival 150", new(LedMappings.MouseOneZone, SteelSeriesDeviceType.OneZone)),
        new(VENDOR_ID, 0x1710, RGBDeviceType.Mouse, "Rival 300", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1720, RGBDeviceType.Mouse, "Rival 310", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1722, RGBDeviceType.Mouse, "Sensei 310", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x170E, RGBDeviceType.Mouse, "Rival 500", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1724, RGBDeviceType.Mouse, "Rival 600", new(LedMappings.MouseEightZone, SteelSeriesDeviceType.EightZone)),
        new(VENDOR_ID, 0x1726, RGBDeviceType.Mouse, "Rival 650", new(LedMappings.MouseEightZone, SteelSeriesDeviceType.EightZone)),
        new(VENDOR_ID, 0x172B, RGBDeviceType.Mouse, "Rival 650", new(LedMappings.MouseEightZone, SteelSeriesDeviceType.EightZone)),
        new(VENDOR_ID, 0x1700, RGBDeviceType.Mouse, "Rival 700", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1824, RGBDeviceType.Mouse, "Rival 3 (Old Firmware)", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x184C, RGBDeviceType.Mouse, "Rival 3", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1830, RGBDeviceType.Mouse, "Rival 3 Wireless", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1832, RGBDeviceType.Mouse, "Sensei Ten", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1838, RGBDeviceType.Mouse, "Aerox 3 Wireless", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x183C, RGBDeviceType.Mouse, "Rival 5", new(LedMappings.MouseTenZone, SteelSeriesDeviceType.TenZone)),
        new(VENDOR_ID, 0x1854, RGBDeviceType.Mouse, "Aerox 5 Wireless", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1852, RGBDeviceType.Mouse, "Aerox 5 Wireless", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1850, RGBDeviceType.Mouse, "Aerox 5 Wired", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x185A, RGBDeviceType.Mouse, "Aerox 9 Wireless", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1878, RGBDeviceType.Mouse, "Aerox 3 CS2 Dragon Lore Edition", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x187A, RGBDeviceType.Mouse, "Aerox 3 CS2 Dragon Lore Edition", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x185C, RGBDeviceType.Mouse, "Aerox 5 Destiny 2 Edition", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x185E, RGBDeviceType.Mouse, "Aerox 5 Destiny 2 Edition", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1860, RGBDeviceType.Mouse, "Aerox 5 Diablo IV Edition", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1862, RGBDeviceType.Mouse, "Aerox 5 Diablo IV Edition", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)),
        new(VENDOR_ID, 0x1730, RGBDeviceType.Mouse, "Rival 710", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x172E, RGBDeviceType.Mouse, "Rival 600 Dota 2 Edition", new(LedMappings.MouseEightZone, SteelSeriesDeviceType.EightZone)),
        new(VENDOR_ID, 0x1834, RGBDeviceType.Mouse, "Sensei Ten CS:GO Neon Rider Edition", new(LedMappings.MouseTwoZone, SteelSeriesDeviceType.TwoZone)),

        // Keyboards
        new(VENDOR_ID, 0x161A, RGBDeviceType.Keyboard, "Apex 3", new(LedMappings.KeyboardTenZone, SteelSeriesDeviceType.TenZone)),
        new(VENDOR_ID, 0x161C, RGBDeviceType.Keyboard, "Apex 5", new(LedMappings.KeyboardMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1612, RGBDeviceType.Keyboard, "Apex 7", new(LedMappings.KeyboardMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1618, RGBDeviceType.Keyboard, "Apex 7 TKL", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x0616, RGBDeviceType.Keyboard, "Apex M750", new(LedMappings.KeyboardMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1600, RGBDeviceType.Keyboard, "Apex M800", new(LedMappings.KeyboardMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1610, RGBDeviceType.Keyboard, "Apex Pro", new(LedMappings.KeyboardMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1614, RGBDeviceType.Keyboard, "Apex Pro TKL", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1628, RGBDeviceType.Keyboard, "Apex Pro TKL 2023", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1644, RGBDeviceType.Keyboard, "Apex Pro TKL Wireless Gen3", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1630, RGBDeviceType.Keyboard, "Apex Pro TKL", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)), // DarthAffe 27.05.2024: This could be a generic wireless connector
        new(VENDOR_ID, 0x1640, RGBDeviceType.Keyboard, "Apex Pro 3", new(LedMappings.KeyboardMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x2036, RGBDeviceType.Keyboard, "MSI Notebook", new(LedMappings.KeyboardNotebookMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x113A, RGBDeviceType.Keyboard, "MSI GE78HX", new(LedMappings.KeyboardMSIGE78Mapping, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1122, RGBDeviceType.Keyboard, "MSI Notebook", new(LedMappings.KeyboardNotebookMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1622, RGBDeviceType.Keyboard, "Apex 3 TKL", new(LedMappings.KeyboardTenZone, SteelSeriesDeviceType.TenZone)),
        new(VENDOR_ID, 0x1620, RGBDeviceType.Keyboard, "Apex 9 Mini", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1634, RGBDeviceType.Keyboard, "Apex 9 TKL", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1642, RGBDeviceType.Keyboard, "Apex Pro TKL Gen 3", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1646, RGBDeviceType.Keyboard, "Apex Pro TKL Gen 3 Wireless", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),
        new(VENDOR_ID, 0x1632, RGBDeviceType.Keyboard, "Apex Pro TKL 2023 Wireless", new(LedMappings.KeyboardTklMappingUk, SteelSeriesDeviceType.PerKey)),

        // Headsets
        new(VENDOR_ID, 0x12AA, RGBDeviceType.Headset, "Arctis 5", new(LedMappings.HeadsetTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1250, RGBDeviceType.Headset, "Arctis 5 Game", new(LedMappings.HeadsetTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1251, RGBDeviceType.Headset, "Arctis 5 Game - Dota 2 edition", new(LedMappings.HeadsetTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x12A8, RGBDeviceType.Headset, "Arctis 5 Game - PUBG edition", new(LedMappings.HeadsetTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1252, RGBDeviceType.Headset, "Arctis Pro Game", new(LedMappings.HeadsetTwoZone, SteelSeriesDeviceType.TwoZone)),

        // Mousepads
        new(VENDOR_ID, 0x1507, RGBDeviceType.Mousepad, "QCK Prism", new(LedMappings.MousepadTwelveZone, SteelSeriesDeviceType.TwelveZone)),
        new(VENDOR_ID, 0x150D, RGBDeviceType.Mousepad, "QCK Prism Cloth", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1516, RGBDeviceType.Mousepad, "QCK Prism Cloth 3XL", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x150A, RGBDeviceType.Mousepad, "QCK Prism Cloth Medium", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1518, RGBDeviceType.Mousepad, "QCK Prism Cloth 4XL", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x151A, RGBDeviceType.Mousepad, "QCK Prism Cloth 5XL", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x151E, RGBDeviceType.Mousepad, "QCK Prism Cloth XL Destiny Edition", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1520, RGBDeviceType.Mousepad, "QCK Prism Cloth XL Destiny 2 Lightfall Edition", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x1514, RGBDeviceType.Mousepad, "QCK Prism Cloth XL CS:GO Neon Rider Edition", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),
        new(VENDOR_ID, 0x151C, RGBDeviceType.Mousepad, "QCK Prism Cloth XL CS:GO Neo Noir Edition", new(LedMappings.MousepadTwoZone, SteelSeriesDeviceType.TwoZone)),

        // Monitors
        new(VENDOR_ID, 0x1126, RGBDeviceType.Monitor, "MGP27C", new(LedMappings.MonitorOnehundredandthreeZone, SteelSeriesDeviceType.OneHundredAndThreeZone)),

        // Speaker
        new(VENDOR_ID, 0x1A05, RGBDeviceType.Speaker, "Arena 9", new(LedMappings.SpeakerFourZone, SteelSeriesDeviceType.FourZone)),
    ]);

    #endregion
}
