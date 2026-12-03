using System;
using System.IO;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the lamps of a Dynamic-Lighting-device.
/// </summary>
/// <remarks>
/// The proxy takes all lamps of a device at once, so the queue keeps the whole frame and sends it with the changed lamps in it.
/// The frame and the line are reused, a write doesn't allocate.
/// </remarks>
internal sealed class DynamicLightingUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly DynamicLightingBinding _binding;

    // red, green and blue of every lamp
    private readonly byte[] _frame;
    private readonly byte[] _line;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DynamicLightingUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="binding">The proxy device the colors are sent to.</param>
    /// <param name="lampCount">The number of lamps of the device.</param>
    internal DynamicLightingUpdateQueue(DeviceUpdateLoop loop, DynamicLightingBinding binding, int lampCount)
        : base(loop)
    {
        this._binding = binding;

        _frame = new byte[lampCount * 3];
        _line = new byte[ProxyProtocol.GetColorsLength(lampCount)];
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sends the kept colors once the device is claimed, the frames rendered before didn't reach it.
    /// </summary>
    internal void OnClaimed() => RequestResend();

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
        {
            Color color = update.Color;
            int offset = update.Key * 3;
            _frame[offset] = color.R8;
            _frame[offset + 1] = color.G8;
            _frame[offset + 2] = color.B8;
        }

        // a device that isn't claimed keeps the colors, claiming it flushes them
        if (_binding.Claim is not { } claim) return UpdateResult.Ok;

        int length = ProxyProtocol.WriteColors(_line, claim.Handle, _frame);
        try
        {
            claim.Client.Send(_line.AsSpan(0, length));
            return UpdateResult.Ok;
        }
        // the closed connection reports the lost session as well
        catch (IOException)
        {
            return UpdateResult.SessionLost;
        }
    }

    #endregion
}
