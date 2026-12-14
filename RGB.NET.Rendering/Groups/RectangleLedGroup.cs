// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a group containing the LEDs of the surface that lay inside a rectangle.
/// </summary>
public sealed class RectangleLedGroup : LedGroup
{
    #region Properties & Fields

    private volatile LedCache? _cache;

    /// <summary>
    /// Gets or sets the area on the surface the LEDs are taken from.
    /// </summary>
    public Rectangle Rectangle
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets the part of a LED that needs to be inside the <see cref="Rectangle"/>, from 0 to 1.
    /// </summary>
    /// <remarks>
    /// 0 takes every LED that overlaps the rectangle at all.
    /// </remarks>
    public float MinOverlap
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <inheritdoc />
    /// <remarks>
    /// It is recalculated when the rectangle or the layout of the surface changed. It is empty while the group is not attached.
    /// </remarks>
    public override ImmutableArray<Led> Leds
    {
        get
        {
            RGBSurface? surface = Surface;
            if (surface == null) return [];

            long layoutVersion = surface.LayoutVersion;
            Rectangle rectangle = Rectangle;
            float minOverlap = MinOverlap;

            LedCache? cache = _cache;
            if ((cache != null) && (cache.Surface == surface) && (cache.LayoutVersion == layoutVersion)
             && (cache.Rectangle == rectangle) && cache.MinOverlap.Equals(minOverlap))
                return cache.Leds;

            ImmutableArray<Led>.Builder leds = ImmutableArray.CreateBuilder<Led>();
            foreach (Led led in surface.Leds)
            {
                // LEDs outside of the rectangle are 0 too, but never overlap
                float overlap = led.AbsoluteBoundary.CalculateIntersectPercentage(rectangle);
                if ((overlap > 0) && (overlap >= minOverlap))
                    leds.Add(led);
            }

            cache = new LedCache(surface, layoutVersion, rectangle, minOverlap, leds.DrainToImmutable());
            _cache = cache;
            return cache.Leds;
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RectangleLedGroup"/> class.
    /// </summary>
    /// <param name="surface">The surface to attach this group to or <c>null</c> if it is not attached on creation.</param>
    /// <param name="rectangle">The area on the surface the LEDs are taken from.</param>
    /// <param name="minOverlap">The part of a LED that needs to be inside the <paramref name="rectangle"/>, from 0 to 1.</param>
    public RectangleLedGroup(RGBSurface? surface, Rectangle rectangle, float minOverlap = 0.5f)
    {
        this.Rectangle = rectangle;
        this.MinOverlap = minOverlap;

        if (surface != null)
            Attach(surface);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RectangleLedGroup"/> class.
    /// </summary>
    /// <param name="surface">The surface to attach this group to or <c>null</c> if it is not attached on creation.</param>
    /// <param name="fromPoint">The first corner of the area on the surface the LEDs are taken from.</param>
    /// <param name="toPoint">The opposite corner of the area on the surface the LEDs are taken from.</param>
    /// <param name="minOverlap">The part of a LED that needs to be inside the area, from 0 to 1.</param>
    public RectangleLedGroup(RGBSurface? surface, Point fromPoint, Point toPoint, float minOverlap = 0.5f)
        : this(surface, new Rectangle(fromPoint, toPoint), minOverlap)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="RectangleLedGroup"/> class with the area spanned by two LEDs.
    /// </summary>
    /// <param name="surface">The surface to attach this group to or <c>null</c> if it is not attached on creation.</param>
    /// <param name="fromLed">The first LED spanning the area.</param>
    /// <param name="toLed">The second LED spanning the area.</param>
    /// <param name="minOverlap">The part of a LED that needs to be inside the area, from 0 to 1.</param>
    public RectangleLedGroup(RGBSurface? surface, Led fromLed, Led toLed, float minOverlap = 0.5f)
        : this(surface, new Rectangle(fromLed.AbsoluteBoundary, toLed.AbsoluteBoundary), minOverlap)
    { }

    #endregion

    private sealed record LedCache(RGBSurface Surface, long LayoutVersion, Rectangle Rectangle, float MinOverlap, ImmutableArray<Led> Leds);
}
