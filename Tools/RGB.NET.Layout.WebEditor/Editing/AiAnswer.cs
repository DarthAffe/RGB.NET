using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the layout in the answer of an AI chat, checked and compared with the shown layout before it is loaded.
/// </summary>
public sealed class AiAnswer
{
    #region Properties & Fields

    /// <summary>
    /// Gets the text of the layout.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// Gets the layout, <c>null</c> if the text has errors.
    /// </summary>
    public DeviceLayout? Layout { get; }

    /// <summary>
    /// Gets the problems of the layout.
    /// </summary>
    public ImmutableArray<LayoutProblem> Problems { get; }

    /// <summary>
    /// Gets the number of errors.
    /// </summary>
    public int Errors => Problems.Count(x => x.Severity == LayoutProblemSeverity.Error);

    /// <summary>
    /// Gets the number of warnings.
    /// </summary>
    public int Warnings => Problems.Count(x => x.Severity == LayoutProblemSeverity.Warning);

    /// <summary>
    /// Gets the number of LEDs of the layout, without its variants.
    /// </summary>
    public int Leds => Layout?.Leds.Length ?? 0;

    /// <summary>
    /// Gets a value indicating whether the layout is compared with another one.
    /// </summary>
    public bool IsCompared { get; }

    /// <summary>
    /// Gets the number of LEDs the other layout does not have, without its variants.
    /// </summary>
    public int Added { get; }

    /// <summary>
    /// Gets the number of LEDs of the other layout this one does not have, without its variants.
    /// </summary>
    public int Removed { get; }

    /// <summary>
    /// Gets the number of LEDs at another position, with another size or shape than in the other layout, without its variants.
    /// </summary>
    public int Changed { get; }

    #endregion

    #region Constructors

    private AiAnswer(string text, LayoutCheckResult result, DeviceLayout? other)
    {
        Text = text;
        Layout = result.Layout;
        Problems = result.Problems;

        if ((Layout == null) || (other == null)) return;

        IsCompared = true;
        Dictionary<string, LedLayout> before = other.Leds.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        HashSet<string> after = new(StringComparer.OrdinalIgnoreCase);
        foreach (LedLayout led in Layout.Leds)
        {
            if (!after.Add(led.Id)) continue;

            if (!before.TryGetValue(led.Id, out LedLayout? old))
                Added++;
            else if (!IsSame(led, old))
                Changed++;
        }

        Removed = before.Keys.Count(x => !after.Contains(x));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the layout from the answer of an AI: the code block with the layout, or the answer itself if it is the layout.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="other">The layout to compare with, like the shown one, <c>null</c> to compare with none.</param>
    /// <returns>The layout of the answer, <c>null</c> if the answer contains none.</returns>
    public static AiAnswer? Read(string answer, DeviceLayout? other)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (AiPrompt.ExtractLayout(answer) is not { } text) return null;

        LayoutCheckResult result = LayoutChecker.Check(Encoding.UTF8.GetBytes(text), "answer");
        return new AiAnswer(text, result, other);
    }

    private static bool IsSame(LedLayout led, LedLayout other)
        => (led.X == other.X) && (led.Y == other.Y) && (led.Width == other.Width) && (led.Height == other.Height)
        && (led.Shape == other.Shape) && string.Equals(led.ShapeData, other.ShapeData, StringComparison.Ordinal);

    #endregion
}
