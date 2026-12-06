using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="AsusDeviceProvider"/>.
/// </summary>
public sealed class AsusDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the extra LED mappings of keyboards.
    /// </summary>
    /// <remarks>
    /// The first one whose regex matches the model of a keyboard adds its LEDs to it.
    /// <para>Note: These LED mappings are based on the indices of the lights of the keyboard.</para>
    /// </remarks>
    public List<AsusKeyboardExtraMapping> KeyboardExtraLedMappings { get; set; } =
    [
        new(new Regex("(ROG Zephyrus Duo 15).*?"), LedMappings.ROGZephyrusDuo15),
        new(new Regex("(ROG Strix G513QM).*?"), LedMappings.ROGStrixG15)
    ];

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        AsusDeviceProviderOptions clone = (AsusDeviceProviderOptions)base.Clone();
        clone.KeyboardExtraLedMappings = KeyboardExtraLedMappings == null ? null! : [.. KeyboardExtraLedMappings];
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (KeyboardExtraLedMappings == null)
            problems.Add(new OptionsProblem(null, nameof(KeyboardExtraLedMappings), $"{nameof(KeyboardExtraLedMappings)} cannot be null."));
        else if (KeyboardExtraLedMappings.Any(x => (x?.Regex == null) || (x.LedMapping == null)))
            problems.Add(new OptionsProblem(null, nameof(KeyboardExtraLedMappings), $"{nameof(KeyboardExtraLedMappings)} cannot contain null."));
    }

    #endregion
}
