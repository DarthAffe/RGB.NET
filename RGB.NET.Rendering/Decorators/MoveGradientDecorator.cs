// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="Decorator" />
/// <inheritdoc cref="IGradientDecorator" />
/// <summary>
/// Represents a decorator which allows to move an <see cref="IGradient"/> by modifying its offset.
/// </summary>
public sealed class MoveGradientDecorator : Decorator, IGradientDecorator
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the speed of the movement in units per second. A negative speed moves the <see cref="IGradient"/> backwards.
    /// The meaning of units differs for the different <see cref="IGradient"/>, but 360 units will always be one complete cycle:
    ///   <see cref="LinearGradient"/>: 360 unit = 1 offset.
    ///   <see cref="RainbowGradient"/>: 1 unit = 1 degree.
    /// </summary>
    public float Speed
    {
        get;
        set => SetProperty(ref field, value);
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveGradientDecorator" /> class.
    /// </summary>
    /// <param name="speed">The speed of the movement in units per second (see <see cref="Speed"/>).</param>
    public MoveGradientDecorator(float speed = 180.0f)
    {
        this.Speed = speed;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void AdvanceCore(in FrameTime time)
    {
        float movement = Speed * (float)time.Delta.TotalSeconds;

        foreach (IDecoratable decoratedObject in DecoratedObjects)
            if (decoratedObject is IGradient gradient)
                gradient.Move(movement);
    }

    #endregion
}
