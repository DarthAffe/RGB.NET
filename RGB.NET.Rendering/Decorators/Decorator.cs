// ReSharper disable MemberCanBePrivate.Global

using System.Collections.Immutable;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="AbstractBindable" />
/// <inheritdoc cref="IDecorator" />
public abstract class Decorator : AbstractBindable, IDecorator
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private long _lastAdvancedFrame;

    /// <inheritdoc />
    public bool IsEnabled
    {
        get;
        set => SetProperty(ref field, value);
    } = true;

    /// <inheritdoc />
    public int Order
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets a bool indicating whether <see cref="AdvanceCore"/> is called while the decorator is disabled.
    /// </summary>
    protected bool AdvanceIfDisabled { get; set; }

    /// <summary>
    /// Gets the objects this decorator is added to.
    /// </summary>
    protected ImmutableArray<IDecoratable> DecoratedObjects { get; private set; } = [];

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="AdvanceCore"/> runs at most once per frame, even if the decorator is added to multiple objects.
    /// </remarks>
    public void Advance(in FrameTime time)
    {
        if (time.FrameNumber == _lastAdvancedFrame) return;
        _lastAdvancedFrame = time.FrameNumber;

        if (IsEnabled || AdvanceIfDisabled)
            AdvanceCore(time);
    }

    /// <summary>
    /// Advances the animation of the decorator to the specified frame.
    /// </summary>
    /// <param name="time">The timing of the frame.</param>
    protected virtual void AdvanceCore(in FrameTime time) { }

    /// <inheritdoc />
    public virtual void OnAttached(IDecoratable decoratable)
    {
        lock (_lock)
            DecoratedObjects = DecoratedObjects.Add(decoratable);
    }

    /// <inheritdoc />
    public virtual void OnDetached(IDecoratable decoratable)
    {
        lock (_lock)
            DecoratedObjects = DecoratedObjects.Remove(decoratable);
    }

    /// <summary>
    /// Removes the decorator from all objects it is added to.
    /// </summary>
    protected void Detach()
    {
        foreach (IDecoratable decoratable in DecoratedObjects)
            decoratable.RemoveDecorator(this);
    }

    #endregion
}
