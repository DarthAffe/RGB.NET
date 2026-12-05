using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents where a LED shown in a variant is defined.
/// </summary>
public enum LedSource
{
    /// <summary>
    /// In the layout itself, every variant without an own LED shows it.
    /// </summary>
    Base,

    /// <summary>
    /// Only in the variant.
    /// </summary>
    Added,

    /// <summary>
    /// In the variant, it replaces the LED of the layout.
    /// </summary>
    Replaced
}

/// <summary>
/// Changes layouts. A change in a variant is made where the LED is defined: a LED of the layout is changed for every variant without an own one.
/// </summary>
public static class LayoutChanges
{
    #region Methods

    /// <summary>
    /// Gets where a LED shown in a variant is defined.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The shown variant, <see cref="KeyboardLayoutType.Unknown"/> for the layout itself.</param>
    /// <param name="id">The id of the LED.</param>
    /// <returns>Where the LED is defined, <c>null</c> if the variant does not show it.</returns>
    public static LedSource? GetSource(DeviceLayout layout, KeyboardLayoutType variant, string id)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(id);

        bool isInBase = layout.Leds.Any(x => Is(x, id));
        if (GetShownVariant(layout, variant) is not { } shown) return isInBase ? LedSource.Base : null;

        if (shown.Leds.Any(x => Is(x, id))) return isInBase ? LedSource.Replaced : LedSource.Added;
        return isInBase && !shown.RemovedLeds.Contains(id, StringComparer.OrdinalIgnoreCase) ? LedSource.Base : null;
    }

    /// <summary>
    /// Changes the values of a layout, not its LEDs.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="change">Changes the values.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Change(DeviceLayout layout, Action<DeviceDraft> change)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(change);

        DeviceDraft draft = DeviceDraft.From(layout);
        change(draft);
        return draft.ToLayout();
    }

    /// <summary>
    /// Changes the values of a LED.
    /// </summary>
    /// <param name="led">The LED.</param>
    /// <param name="change">Changes the values.</param>
    /// <returns>The changed LED.</returns>
    public static LedLayout Change(LedLayout led, Action<LedDraft> change)
    {
        ArgumentNullException.ThrowIfNull(led);
        ArgumentNullException.ThrowIfNull(change);

        LedDraft draft = LedDraft.From(led);
        change(draft);
        return draft.ToLayout();
    }

    /// <summary>
    /// Changes LEDs shown in a variant where they are defined.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The shown variant, <see cref="KeyboardLayoutType.Unknown"/> for the layout itself.</param>
    /// <param name="ids">The ids of the LEDs.</param>
    /// <param name="change">Changes a LED.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout ChangeLeds(DeviceLayout layout, KeyboardLayoutType variant, IEnumerable<string> ids, Action<LedDraft> change)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(change);

        HashSet<string> changed = new(ids, StringComparer.OrdinalIgnoreCase);
        LayoutVariant? shown = GetShownVariant(layout, variant);

        // The LEDs of the variant hide the ones of the layout
        HashSet<string> hidden = new(StringComparer.OrdinalIgnoreCase);
        if (shown != null)
        {
            hidden.UnionWith(shown.Leds.Select(x => x.Id));
            hidden.UnionWith(shown.RemovedLeds);
        }

        ImmutableArray<LedLayout> leds = [.. layout.Leds.Select(x => changed.Contains(x.Id) && !hidden.Contains(x.Id) ? Change(x, change) : x)];
        ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants = shown == null
                                                                             ? layout.Variants
                                                                             : layout.Variants.SetItem(variant, new LayoutVariant
                                                                             {
                                                                                 Leds = [.. shown.Leds.Select(x => changed.Contains(x.Id) ? Change(x, change) : x)],
                                                                                 RemovedLeds = shown.RemovedLeds
                                                                             });

        return Change(layout, x =>
        {
            x.Leds = leds;
            x.Variants = variants;
        });
    }

    /// <summary>
    /// Moves LEDs shown in a variant where they are defined.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The shown variant, <see cref="KeyboardLayoutType.Unknown"/> for the layout itself.</param>
    /// <param name="ids">The ids of the LEDs.</param>
    /// <param name="x">The horizontal distance in mm.</param>
    /// <param name="y">The vertical distance in mm.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Move(DeviceLayout layout, KeyboardLayoutType variant, IEnumerable<string> ids, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(layout);

        Size unit = layout.Unit;
        return ChangeLeds(layout, variant, ids, led =>
        {
            led.X = Snapping.Clean(led.X + x, unit.Width);
            led.Y = Snapping.Clean(led.Y + y, unit.Height);
        });
    }

    /// <summary>
    /// Adds LEDs to the layout or to a variant.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The variant to add them to, <see cref="KeyboardLayoutType.Unknown"/> for the layout itself.</param>
    /// <param name="leds">The LEDs.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Add(DeviceLayout layout, KeyboardLayoutType variant, IEnumerable<LedLayout> leds)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(leds);

        ImmutableArray<LedLayout> added = [.. leds];
        if (GetShownVariant(layout, variant) is not { } shown)
            return Change(layout, x => x.Leds = layout.Leds.AddRange(added));

        // A removed LED that is added again replaces the one of the layout
        HashSet<string> ids = new(added.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
        return WithVariant(layout, variant, new LayoutVariant
        {
            Leds = shown.Leds.AddRange(added),
            RemovedLeds = [.. shown.RemovedLeds.Where(x => !ids.Contains(x))]
        });
    }

    /// <summary>
    /// Removes LEDs from what a variant shows.
    /// </summary>
    /// <remarks>
    /// The variant removes LEDs of the layout, its own ones are deleted.
    /// For the layout itself the LEDs are deleted, variants with own LEDs of the ids keep them.
    /// </remarks>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The shown variant, <see cref="KeyboardLayoutType.Unknown"/> for the layout itself.</param>
    /// <param name="ids">The ids of the LEDs.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Remove(DeviceLayout layout, KeyboardLayoutType variant, IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(ids);

        HashSet<string> removed = new(ids, StringComparer.OrdinalIgnoreCase);
        if (GetShownVariant(layout, variant) is not { } shown)
        {
            // Nothing is left to remove for the variants
            ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants = layout.Variants.ToImmutableDictionary(
                x => x.Key, x => new LayoutVariant { Leds = x.Value.Leds, RemovedLeds = [.. x.Value.RemovedLeds.Where(id => !removed.Contains(id))] });

            return Change(layout, x =>
            {
                x.Leds = [.. layout.Leds.Where(led => !removed.Contains(led.Id))];
                x.Variants = variants;
            });
        }

        HashSet<string> removedFromBase = new(layout.Leds.Select(x => x.Id).Where(removed.Contains), StringComparer.OrdinalIgnoreCase);
        return WithVariant(layout, variant, new LayoutVariant
        {
            Leds = [.. shown.Leds.Where(x => !removed.Contains(x.Id))],
            RemovedLeds = [.. shown.RemovedLeds.Concat(removedFromBase.Where(x => !shown.RemovedLeds.Contains(x, StringComparer.OrdinalIgnoreCase)))]
        });
    }

    /// <summary>
    /// Replaces a LED shown in a variant by others where it is defined, like the pieces of a sliced shape. They take its place in the list.
    /// </summary>
    /// <remarks>
    /// A LED of the layout itself is replaced there, variants that remove it remove the new LEDs instead.
    /// </remarks>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The shown variant, <see cref="KeyboardLayoutType.Unknown"/> for the layout itself.</param>
    /// <param name="id">The id of the replaced LED.</param>
    /// <param name="leds">The new LEDs.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Split(DeviceLayout layout, KeyboardLayoutType variant, string id, IEnumerable<LedLayout> leds)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(leds);

        ImmutableArray<LedLayout> added = [.. leds];
        ImmutableArray<LedLayout> ReplaceIn(ImmutableArray<LedLayout> list)
        {
            for (int i = 0; i < list.Length; i++)
                if (Is(list[i], id))
                    return list.RemoveAt(i).InsertRange(i, added);

            return list;
        }

        switch (GetSource(layout, variant, id))
        {
            case LedSource.Replaced or LedSource.Added:
                LayoutVariant shown = GetShownVariant(layout, variant)!;
                return WithVariant(layout, variant, new LayoutVariant { Leds = ReplaceIn(shown.Leds), RemovedLeds = shown.RemovedLeds });

            case LedSource.Base:
                ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants = layout.Variants.ToImmutableDictionary(
                    x => x.Key, x => new LayoutVariant
                    {
                        Leds = x.Value.Leds,
                        RemovedLeds = [.. x.Value.RemovedLeds.SelectMany(removed => string.Equals(removed, id, StringComparison.OrdinalIgnoreCase) ? added.Select(led => led.Id) : [removed])]
                    });

                return Change(layout, x =>
                {
                    x.Leds = ReplaceIn(layout.Leds);
                    x.Variants = variants;
                });

            default:
                return layout;
        }
    }

    /// <summary>
    /// Changes the id of a LED in the layout and in every variant.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="id">The id of the LED.</param>
    /// <param name="newId">The new id.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Rename(DeviceLayout layout, string id, string newId)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(newId);

        LedLayout RenameLed(LedLayout led) => Is(led, id) ? Change(led, x => x.Id = newId) : led;
        string RenameId(string removed) => string.Equals(removed, id, StringComparison.OrdinalIgnoreCase) ? newId : removed;

        ImmutableDictionary<KeyboardLayoutType, LayoutVariant> variants = layout.Variants.ToImmutableDictionary(
            x => x.Key, x => new LayoutVariant { Leds = [.. x.Value.Leds.Select(RenameLed)], RemovedLeds = [.. x.Value.RemovedLeds.Select(RenameId)] });

        return Change(layout, x =>
        {
            x.Leds = [.. layout.Leds.Select(RenameLed)];
            x.Variants = variants;
        });
    }

    /// <summary>
    /// Gives a variant own copies of LEDs of the layout, so they can be changed for the variant only.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The variant.</param>
    /// <param name="ids">The ids of the LEDs, ones the variant already has are left as they are.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Replace(DeviceLayout layout, KeyboardLayoutType variant, IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(ids);

        if (GetShownVariant(layout, variant) is not { } shown) return layout;

        HashSet<string> replaced = new(ids, StringComparer.OrdinalIgnoreCase);
        replaced.ExceptWith(shown.Leds.Select(x => x.Id));
        replaced.ExceptWith(shown.RemovedLeds);

        return WithVariant(layout, variant, new LayoutVariant
        {
            Leds = shown.Leds.AddRange(layout.Leds.Where(x => replaced.Contains(x.Id))),
            RemovedLeds = shown.RemovedLeds
        });
    }

    /// <summary>
    /// Deletes the own LEDs of a variant that replace LEDs of the layout, so the variant shows the ones of the layout again.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="variant">The variant.</param>
    /// <param name="ids">The ids of the LEDs, LEDs only the variant has are left as they are.</param>
    /// <returns>The changed layout.</returns>
    public static DeviceLayout Restore(DeviceLayout layout, KeyboardLayoutType variant, IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(ids);

        if (GetShownVariant(layout, variant) is not { } shown) return layout;

        HashSet<string> restored = new(ids, StringComparer.OrdinalIgnoreCase);
        restored.IntersectWith(layout.Leds.Select(x => x.Id));

        return WithVariant(layout, variant, new LayoutVariant
        {
            Leds = [.. shown.Leds.Where(x => !restored.Contains(x.Id))],
            RemovedLeds = [.. shown.RemovedLeds.Where(x => !restored.Contains(x))]
        });
    }

    private static LayoutVariant? GetShownVariant(DeviceLayout layout, KeyboardLayoutType variant)
        => (variant != KeyboardLayoutType.Unknown) && layout.Variants.TryGetValue(variant, out LayoutVariant? shown) ? shown : null;

    private static DeviceLayout WithVariant(DeviceLayout layout, KeyboardLayoutType type, LayoutVariant variant)
        => Change(layout, x => x.Variants = layout.Variants.SetItem(type, variant));

    private static bool Is(LedLayout led, string id) => string.Equals(led.Id, id, StringComparison.OrdinalIgnoreCase);

    #endregion
}
