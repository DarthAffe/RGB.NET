using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a group containing every LED of the surface, including the ones of devices attached later.
/// </summary>
public sealed class SurfaceLedGroup : LedGroup
{
    #region Properties & Fields

    private volatile LedCache? _cache;

    /// <inheritdoc />
    /// <remarks>
    /// It's recalculated when the layout of the surface changed. It's empty while the group isn't attached.
    /// </remarks>
    public override ImmutableArray<Led> Leds
    {
        get
        {
            RGBSurface? surface = Surface;
            if (surface == null) return [];

            long layoutVersion = surface.LayoutVersion;
            LedCache? cache = _cache;
            if ((cache != null) && (cache.Surface == surface) && (cache.LayoutVersion == layoutVersion))
                return cache.Leds;

            cache = new LedCache(surface, layoutVersion, [.. surface.Leds]);
            _cache = cache;
            return cache.Leds;
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SurfaceLedGroup"/> class.
    /// </summary>
    /// <param name="surface">The surface to attach this group to or <c>null</c> if it isn't attached on creation.</param>
    public SurfaceLedGroup(RGBSurface? surface = null)
    {
        if (surface != null)
            Attach(surface);
    }

    #endregion

    private sealed record LedCache(RGBSurface Surface, long LayoutVersion, ImmutableArray<Led> Leds);
}
