using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the LEDs of an OpenRGB-device.
/// </summary>
/// <remarks>
/// The colors are written into the controller, which sends all its LEDs once per update pass.
/// </remarks>
internal sealed class OpenRGBUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly OpenRGBBinding _binding;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="binding">The controller and offset the device writes to.</param>
    internal OpenRGBUpdateQueue(DeviceUpdateLoop loop, OpenRGBBinding binding)
        : base(loop)
    {
        this._binding = binding;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        OpenRGBBinding.Target target = _binding.Current;
        foreach (LedUpdate<int> update in batch.Changed)
            target.Controller.SetColor(target.LedOffset + update.Key, update.Color);

        // The controller still holds every color, it only has to send them again
        if (batch.IsHeartbeat)
            target.Controller.MarkDirty();

        return UpdateResult.Ok;
    }

    #endregion
}
