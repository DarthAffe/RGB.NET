// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="Decorator" />
/// <inheritdoc cref="IBrushDecorator" />
/// <summary>
/// Represents a decorator which allows to flash a brush by modifying its opacity.
/// </summary>
/// <remarks>
/// The opacity follows an envelope close to a synthesizer envelope. (See <see href="http://en.wikipedia.org/wiki/Synthesizer#ADSR_envelope" /> as reference)<br />
/// One cycle is attack, decay, sustain, release and the pause of <see cref="Interval"/>.
/// </remarks>
public sealed class FlashDecorator : Decorator, IBrushDecorator
{
    #region Properties & Fields

    private float _elapsed;
    private int _repetitionCount;
    private float _currentValue;

    /// <summary>
    /// Gets or sets the attack-time (in seconds) of the decorator. (default: 0.2)
    /// </summary>
    public float Attack
    {
        get;
        set => SetProperty(ref field, value);
    } = 0.2f;

    /// <summary>
    /// Gets or sets the decay-time (in seconds) of the decorator. (default: 0)
    /// </summary>
    public float Decay
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets the sustain-time (in seconds) of the decorator. (default: 0.3)<br />
    /// Note that this value for naming reasons represents the time NOT the level.
    /// </summary>
    public float Sustain
    {
        get;
        set => SetProperty(ref field, value);
    } = 0.3f;

    /// <summary>
    /// Gets or sets the release-time (in seconds) of the decorator. (default: 0.2)
    /// </summary>
    public float Release
    {
        get;
        set => SetProperty(ref field, value);
    } = 0.2f;

    /// <summary>
    /// Gets or sets the level to which the opacity (percentage) should raise in the attack-cycle. (default: 1)
    /// </summary>
    public float AttackValue
    {
        get;
        set => SetProperty(ref field, value);
    } = 1;

    /// <summary>
    /// Gets or sets the level at which the opacity (percentage) should stay in the sustain-cycle. (default: 1)
    /// </summary>
    public float SustainValue
    {
        get;
        set => SetProperty(ref field, value);
    } = 1;

    /// <summary>
    /// Gets or sets the level at which the opacity (percentage) should stay in the pause-cycle. (default: 0)
    /// </summary>
    public float PauseValue
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets the time (in seconds) of the pause between two flashes. (default: 1)
    /// </summary>
    public float Interval
    {
        get;
        set => SetProperty(ref field, value);
    } = 1;

    /// <summary>
    /// Gets or sets the amount of repetitions the decorator should do until it is finished and removes itself. Zero means infinite. (default: 0)
    /// </summary>
    public int Repetitions
    {
        get;
        set => SetProperty(ref field, value);
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="FlashDecorator"/> class.
    /// </summary>
    /// <param name="advanceIfDisabled">A bool indicating whether the decorator keeps flashing while it is disabled.</param>
    public FlashDecorator(bool advanceIfDisabled = false)
    {
        this.AdvanceIfDisabled = advanceIfDisabled;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// Multiplies the alpha of every color with the current value of the envelope.
    /// </remarks>
    public void Apply(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> colors)
    {
        float value = _currentValue;
        for (int i = 0; i < colors.Length; i++)
            colors[i] = colors[i].WithAlpha(colors[i].A * value);
    }

    /// <inheritdoc />
    protected override void AdvanceCore(in FrameTime time)
    {
        float attack = Math.Max(Attack, 0);
        float decay = Math.Max(Decay, 0);
        float sustain = Math.Max(Sustain, 0);
        float release = Math.Max(Release, 0);
        float cycle = attack + decay + sustain + release + Math.Max(Interval, 0);

        _elapsed += (float)time.Delta.TotalSeconds;
        if ((cycle > 0) && (_elapsed >= cycle))
        {
            int completed = (int)(_elapsed / cycle);
            _elapsed -= completed * cycle;

            int repetitions = Repetitions;
            _repetitionCount += completed;
            if ((repetitions > 0) && (_repetitionCount >= repetitions))
            {
                Detach();
                return;
            }
        }

        _currentValue = GetValue(_elapsed, attack, decay, sustain, release);
    }

    private float GetValue(float time, float attack, float decay, float sustain, float release)
    {
        if (time < attack) return PauseValue + ((time / attack) * (AttackValue - PauseValue));
        time -= attack;

        if (time < decay) return AttackValue + ((time / decay) * (SustainValue - AttackValue));
        time -= decay;

        if (time < sustain) return SustainValue;
        time -= sustain;

        if (time < release) return SustainValue + ((time / release) * (PauseValue - SustainValue));

        return PauseValue;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Restarts the flash.
    /// </remarks>
    public override void OnAttached(IDecoratable decoratable)
    {
        base.OnAttached(decoratable);

        _elapsed = 0;
        _repetitionCount = 0;
        _currentValue = PauseValue;
    }

    #endregion
}
