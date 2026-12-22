using System;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue streaming the channels of an entertainment configuration.
/// </summary>
/// <remarks>
/// Every write sends all channels. Until the streaming is started nothing is sent, all colors are sent once it is.
/// </remarks>
internal sealed class PhilipsHueUpdateQueue : UpdateQueue<int>
{
    #region Properties & Fields

    private readonly PhilipsHueTarget _target;
    private readonly PhilipsHueFrame _frame;
    private readonly Action _resend;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PhilipsHueUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="target">The streaming to the entertainment configuration.</param>
    /// <param name="channels">The channels of the configuration.</param>
    internal PhilipsHueUpdateQueue(DeviceUpdateLoop loop, PhilipsHueTarget target, ImmutableArray<PhilipsHueChannel> channels)
        : base(loop, MAX_COLOR_RESOLUTION)
    {
        this._target = target;

        _frame = new PhilipsHueFrame(target.ConfigurationId, [.. channels.Select(x => x.Id)]);

        _resend = RequestResend;
        target.Attach(_resend);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override UpdateResult Update(in UpdateBatch<int> batch)
    {
        foreach (LedUpdate<int> update in batch.Changed)
            _frame.SetColor(update.Key, update.Color);

        // Without a session the colors are kept and sent once it is open
        _target.Send(_frame);
        return UpdateResult.Ok;
    }

    /// <inheritdoc />
    protected override void OnRebind()
    {
        // The bridge was gone, so it ended the streaming
        _target.RequestStart();
    }

    /// <inheritdoc />
    protected override void OnDisposed() => _target.Detach(_resend);

    #endregion
}
