// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <summary>
/// Offers some extensions and helper-methods for <see cref="LedGroup"/> related things.
/// </summary>
public static class LedGroupExtensions
{
    /// <param name="group">The group.</param>
    extension(LedGroup group)
    {
        /// <summary>
        /// Converts the group to a <see cref="ListLedGroup"/> containing its current LEDs.
        /// If it isn't a <see cref="ListLedGroup"/> already it's detached and replaced by a new one with the same settings, attached to the same surface.
        /// </summary>
        /// <returns>The converted group.</returns>
        public ListLedGroup ToListLedGroup()
        {
            if (group is ListLedGroup listLedGroup) return listLedGroup;

            // taken before detaching, groups following the surface are empty after
            RGBSurface? surface = group.Surface;
            ImmutableArray<Led> leds = group.Leds;
            group.Detach();

            listLedGroup = new ListLedGroup(null, leds)
            {
                Brush = group.Brush,
                ZIndex = group.ZIndex,
                BlendMode = group.BlendMode,
                Opacity = group.Opacity,
                IsEnabled = group.IsEnabled
            };

            if (surface != null)
                listLedGroup.Attach(surface);

            return listLedGroup;
        }

        /// <summary>
        /// Converts the group to a <see cref="ListLedGroup"/> (see <see cref="ToListLedGroup"/>) and removes the specified LEDs from it.
        /// </summary>
        /// <param name="leds">The LEDs to remove.</param>
        /// <returns>The converted group.</returns>
        public ListLedGroup Exclude(params ReadOnlySpan<Led> leds)
        {
            ListLedGroup listLedGroup = group.ToListLedGroup();
            foreach (Led led in leds)
                listLedGroup.Remove(led);

            return listLedGroup;
        }
    }
}
