using System.Text.Unicode;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X.Bitwizard;

/// <summary>
/// Represents the update-queue sending the changed LEDs of a stripe of a Bitwizard controller.
/// </summary>
internal sealed class BitwizardUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly BitwizardController _controller;
    private readonly int _ledOffset;

    // "pix {led} {RRGGBB}\n"
    private readonly byte[] _command = new byte[32];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BitwizardUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="controller">The controller of the stripe.</param>
    /// <param name="ledOffset">The index of the first LED of the stripe on the controller.</param>
    internal BitwizardUpdateQueue(DeviceUpdateLoop loop, BitwizardController controller, int ledOffset)
        : base(loop)
    {
        this._controller = controller;
        this._ledOffset = ledOffset;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        // only heartbeats come without changes
        if (batch.Changed.IsEmpty) return _controller.Ping();

        foreach (LedUpdate<int> update in batch.Changed)
        {
            Utf8.TryWrite(_command, $"pix {_ledOffset + update.Key} {update.Color.R8:X2}{update.Color.G8:X2}{update.Color.B8:X2}\n", out int length);

            UpdateResult result = _controller.Send(_command, length);
            if (result != UpdateResult.Ok) return result;
        }

        return UpdateResult.Ok;
    }

    #endregion
}
