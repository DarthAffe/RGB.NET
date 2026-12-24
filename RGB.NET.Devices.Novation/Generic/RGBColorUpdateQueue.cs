using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Novation.Native;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue performing updates for a RGB-color novation device.
/// </summary>
internal sealed class RGBColorUpdateQueue : MidiUpdateQueue
{
    #region Constants

    // Velocity colors, source: http://www.launchpadfun.com/downloads_de/velocity-colors/
    internal static readonly (byte r, byte g, byte b, byte velocity)[] COLOR_PALETTE =
    [
        (0, 0, 0, 0),
        (28, 28, 28, 1),
        (124, 124, 124, 2),
        (252, 252, 252, 3),
        (255, 77, 71, 4),
        (255, 10, 0, 5),
        (90, 1, 0, 6),
        (25, 0, 0, 7),
        (255, 189, 98, 8),
        (255, 86, 0, 9),
        (90, 29, 0, 10),
        (36, 24, 0, 11),
        (253, 253, 33, 12),
        (253, 253, 0, 13),
        (88, 88, 0, 14),
        (24, 24, 0, 15),
        (128, 253, 42, 16),
        (64, 253, 0, 17),
        (22, 88, 0, 18),
        (19, 40, 0, 19),
        (52, 253, 43, 20),
        (0, 253, 0, 21),
        (0, 88, 0, 22),
        (0, 24, 0, 23),
        (51, 253, 70, 24),
        (50, 253, 126, 28),
        (0, 253, 58, 29),
        (0, 88, 20, 30),
        (0, 28, 15, 31),
        (47, 252, 176, 32),
        (0, 252, 145, 33),
        (0, 88, 49, 34),
        (0, 24, 15, 35),
        (57, 191, 255, 36),
        (0, 167, 255, 37),
        (0, 64, 81, 38),
        (0, 16, 24, 39),
        (65, 134, 255, 40),
        (0, 80, 255, 41),
        (0, 26, 90, 42),
        (0, 7, 25, 43),
        (70, 71, 255, 44),
        (0, 0, 255, 45),
        (0, 0, 91, 46),
        (0, 0, 25, 47),
        (131, 71, 255, 48),
        (80, 0, 255, 49),
        (22, 0, 103, 50),
        (11, 0, 50, 51),
        (255, 73, 255, 52),
        (255, 0, 255, 53),
        (90, 0, 90, 54),
        (25, 0, 25, 55),
        (255, 77, 132, 56),
        (255, 7, 82, 57),
        (90, 1, 27, 58),
        (33, 0, 16, 59),
        (255, 25, 0, 60),
        (155, 53, 0, 61),
        (122, 81, 0, 62),
        (62, 100, 0, 63),
        (0, 56, 0, 64),
        (0, 84, 50, 65),
        (0, 83, 126, 66),
        (0, 68, 77, 68),
        (27, 0, 210, 69),
        (32, 32, 32, 71),
        (186, 253, 0, 73),
        (170, 237, 0, 74),
        (86, 253, 0, 75),
        (0, 136, 0, 76),
        (0, 252, 122, 77),
        (0, 27, 255, 79),
        (53, 0, 255, 80),
        (119, 0, 255, 81),
        (180, 23, 126, 82),
        (65, 32, 0, 83),
        (255, 74, 0, 84),
        (131, 225, 0, 85),
        (101, 253, 0, 86),
        (69, 253, 97, 89),
        (0, 252, 202, 90),
        (80, 134, 255, 91),
        (39, 77, 201, 92),
        (130, 122, 237, 93),
        (211, 12, 255, 94),
        (255, 6, 90, 95),
        (255, 125, 0, 96),
        (185, 177, 0, 97),
        (138, 253, 0, 98),
        (130, 93, 0, 99),
        (57, 40, 0, 100),
        (13, 76, 5, 101),
        (0, 80, 55, 102),
        (19, 19, 41, 103),
        (16, 31, 90, 104),
        (106, 60, 23, 105),
        (172, 4, 0, 106),
        (225, 81, 53, 107),
        (220, 105, 0, 108),
        (255, 255, 0, 109),
        (153, 225, 0, 110),
        (95, 181, 0, 111),
        (27, 27, 49, 112),
        (220, 253, 84, 113),
        (118, 252, 184, 114),
        (150, 151, 255, 115),
        (139, 97, 255, 116),
        (64, 64, 64, 117),
        (116, 116, 116, 118),
        (222, 252, 252, 119),
        (164, 4, 0, 120),
        (53, 0, 0, 121),
        (0, 209, 0, 122),
        (0, 64, 0, 123),
        (61, 48, 0, 125),
        (180, 93, 0, 126),
        (74, 20, 0, 127)
    ];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RGBColorUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="ports">The MIDI ports the port of the device is opened from.</param>
    /// <param name="deviceId">The id of the device this queue is performing updates for.</param>
    /// <param name="disposed">Called once the queue is disposed.</param>
    internal RGBColorUpdateQueue(DeviceUpdateLoop loop, IMidiOutputPorts ports, DeviceId deviceId, Action<MidiUpdateQueue> disposed)
        : base(loop, ports, deviceId, disposed)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void TurnOff(IMidiOutput output, LaunchpadLayout layout)
    {
        foreach ((_, NovationLedKey key, _, _) in layout.Leds)
            if (output.Send(key.CreateMessage(0)) != _WinMM.MMSYSERR_NOERROR)
                return;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The velocity of the closest color of the palette is used.
    /// </remarks>
    protected override byte GetVelocity(Color color) => ConvertColor(color);

    /// <summary>
    /// Convert a <see cref="Color"/> to its novation-representation.
    /// </summary>
    /// <param name="color">The <see cref="Color"/> to convert.</param>
    /// <returns>The novation-representation of the <see cref="Color"/>.</returns>
    internal static byte ConvertColor(Color color)
    {
        int r = color.R8;
        int g = color.G8;
        int b = color.B8;

        byte bestVelocity = 0;
        long bestMatchDistance = long.MaxValue;
        foreach ((byte pr, byte pg, byte pb, byte velocity) in COLOR_PALETTE)
        {
            // Redmean distance like ColorExtensions.DistanceTo, the root does not change the order
            long rmean = (r + pr) / 2;
            long dr = r - pr;
            long dg = g - pg;
            long db = b - pb;
            long distance = (((512 + rmean) * dr * dr) >> 8) + (4 * dg * dg) + (((767 - rmean) * db * db) >> 8);

            if (distance < bestMatchDistance)
            {
                bestVelocity = velocity;
                bestMatchDistance = distance;
            }
        }

        return bestVelocity;
    }

    #endregion
}
