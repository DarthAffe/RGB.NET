// ReSharper disable MemberCanBePrivate.Global

using System;
using System.Collections.Immutable;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a group of LEDs a <see cref="IBrush"/> is drawn on.
/// </summary>
/// <remarks>
/// The colors of a surface are cleared after every commit, so a group with an <see cref="Opacity"/> below 1 is blended over the groups below it.
/// If <see cref="SurfaceOptions.ClearAfterCommit"/> is turned off, the colors are kept and such a group is also blended over its own result of the last frame.
/// </remarks>
public abstract class LedGroup : AbstractBindable
{
    #region Properties & Fields

    private readonly Lock _attachLock = new();
    private LedGroupRenderer? _renderer;

    /// <summary>
    /// Gets the surface this group is attached to or <c>null</c> if it is not attached.
    /// </summary>
    public RGBSurface? Surface { get; private set; }

    /// <summary>
    /// Gets or sets the brush drawn on this group.
    /// </summary>
    public IBrush? Brush
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets the z-index of this group.
    /// </summary>
    /// <remarks>
    /// Groups are drawn in ascending z-index, groups with the same z-index in the order they were attached.
    /// </remarks>
    public int ZIndex
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets the mode the colors of this group are blended into the colors that are already there.
    /// </summary>
    public BlendMode BlendMode
    {
        get;
        set => SetProperty(ref field, value);
    } = BlendMode.Normal;

    /// <summary>
    /// Gets or sets the opacity of this group in the range [0..1].
    /// </summary>
    /// <remarks>
    /// It is applied on top of the opacity of the brush.
    /// </remarks>
    public float Opacity
    {
        get;
        set => SetProperty(ref field, value);
    } = 1.0f;

    /// <summary>
    /// Gets or sets a bool indicating whether this group is drawn.
    /// </summary>
    public bool IsEnabled
    {
        get;
        set => SetProperty(ref field, value);
    } = true;

    /// <summary>
    /// Gets the LEDs of this group.
    /// </summary>
    /// <remarks>
    /// It is a snapshot that is replaced on every change. LEDs of devices that are not attached to the <see cref="Surface"/> are skipped when the group is drawn.
    /// Implementations should return the same array as long as nothing changed, the renderer only recalculates its data for this group if it gets a different one.
    /// </remarks>
    public abstract ImmutableArray<Led> Leds { get; }

    #endregion

    #region Methods

    /// <summary>
    /// Attaches this group to the specified surface to draw it on every frame.
    /// </summary>
    /// <remarks>
    /// Does nothing if it is already attached to that surface.
    /// If the surface of the group does not draw it anymore, for example because it is disposed, the group is detached from it first.
    /// </remarks>
    /// <param name="surface">The surface to attach to.</param>
    /// <exception cref="InvalidOperationException">The group is already attached to another surface.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="surface"/> is disposed.</exception>
    public void Attach(RGBSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);

        RGBSurface? oldSurface;
        lock (_attachLock)
        {
            oldSurface = Surface;
            if ((_renderer != null) && (oldSurface != null) && oldSurface.Renderers.Contains(_renderer))
            {
                if (oldSurface == surface) return;
                throw new InvalidOperationException("The group is already attached to another surface.");
            }

            LedGroupRenderer renderer = surface.GetOrAddRenderer(static _ => new LedGroupRenderer());
            _renderer?.Remove(this);
            renderer.Add(this);

            _renderer = renderer;
            Surface = surface;
        }

        if (oldSurface != surface)
            OnPropertyChanged(nameof(Surface));
    }

    /// <summary>
    /// Detaches this group from its surface.
    /// </summary>
    /// <returns><c>true</c> if the group was detached; <c>false</c> if it was not attached.</returns>
    public bool Detach()
    {
        lock (_attachLock)
        {
            if (_renderer == null) return false;

            _renderer.Remove(this);
            _renderer = null;
            Surface = null;
        }

        OnPropertyChanged(nameof(Surface));
        return true;
    }

    #endregion
}
