using System;
using System.Buffers.Binary;

namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Contains the layout of a frame of the external control stream, version 2.
/// </summary>
/// <remarks>
/// A frame is the number of panels, then for every panel its id, red, green, blue, white and the transition time. Numbers of 2 bytes are big endian.
/// The white LED is ignored by the devices.
/// </remarks>
internal static class NanoleafFrame
{
    #region Constants

    internal const int HEADER_SIZE = 2;
    internal const int PANEL_SIZE = 8;

    internal const int COLOR_OFFSET = 2;
    internal const int TRANSITION_TIME_OFFSET = 6;

    /// <summary>
    /// The time a panel takes to change to its new color, in 100 ms.
    /// </summary>
    /// <remarks>
    /// It is the time between two frames at the highest rate, so the panels fade from frame to frame.
    /// </remarks>
    internal const ushort TRANSITION_TIME = 1;

    #endregion

    #region Methods

    /// <summary>
    /// Creates a frame for the specified panels, all black.
    /// </summary>
    /// <param name="panelIds">The ids of the panels.</param>
    /// <returns>The frame.</returns>
    internal static byte[] Create(ReadOnlySpan<int> panelIds)
    {
        byte[] frame = new byte[HEADER_SIZE + (panelIds.Length * PANEL_SIZE)];
        BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)panelIds.Length);

        for (int i = 0; i < panelIds.Length; i++)
        {
            Span<byte> panel = frame.AsSpan(HEADER_SIZE + (i * PANEL_SIZE), PANEL_SIZE);
            BinaryPrimitives.WriteUInt16BigEndian(panel, (ushort)panelIds[i]);
            BinaryPrimitives.WriteUInt16BigEndian(panel[TRANSITION_TIME_OFFSET..], TRANSITION_TIME);
        }

        return frame;
    }

    /// <summary>
    /// Gets the offset of the color of the panel at the specified index.
    /// </summary>
    /// <param name="index">The index of the panel in the frame.</param>
    /// <returns>The offset of its red byte.</returns>
    internal static int GetColorOffset(int index) => HEADER_SIZE + (index * PANEL_SIZE) + COLOR_OFFSET;

    #endregion
}
