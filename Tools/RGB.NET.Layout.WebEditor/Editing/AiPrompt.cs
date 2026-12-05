using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Writes the prompt that lets an AI chat create or fix a layout and reads the layout from its answer.
/// The prompt goes through the clipboard, the editor talks to no AI itself.
/// </summary>
public static partial class AiPrompt
{
    #region Constants

    private const string DEFAULT_TASK_NEW = "Create the layout of the device I describe or show you. Ask me for what is missing.";
    private const string DEFAULT_TASK_FIX = "Fix the problems of the layout below and complete it where something is missing.";

    #endregion

    #region Methods

    /// <summary>
    /// Writes the prompt: the task, the rules, the layout with its problems and the guide to the format.
    /// </summary>
    /// <param name="document">The layout to change, <c>null</c> to create a new one.</param>
    /// <param name="task">What the AI should do, a default task if <c>null</c> or empty.</param>
    /// <param name="includeGuide"><c>false</c> to leave out the guide, like for a chat that has the rgbnet-layout skill.</param>
    /// <returns>The prompt in Markdown.</returns>
    public static string Create(LayoutDocument? document, string? task, bool includeGuide = true)
    {
        bool hasLayout = document != null;
        task = string.IsNullOrWhiteSpace(task) ? hasLayout ? DEFAULT_TASK_FIX : DEFAULT_TASK_NEW : task.Trim();

        StringBuilder prompt = new();
        prompt.Append("You write a device layout for RGB.NET, a C# library for RGB devices, in its JSON layout format. ")
              .Append(includeGuide
                          ? "The guide below describes the format and how keyboards and other devices are laid out.\n\n"
                          : "The rgbnet-layout skill describes the format and how keyboards and other devices are laid out.\n\n");

        prompt.Append("## Task\n").Append(task).Append("\n\n");

        prompt.Append("## Rules\n")
              .Append("- Answer with the complete layout in one ```jsonc code block, it is pasted back into the editor as it is. Short comments in it are fine.\n")
              .Append("- Keep `\"format\": 2`. A number is mm, a string like `\"1.5u\"` is in units. Use rows for keys and `grid`, `ring` or `first` with `count` for numbered LEDs instead of listing them one by one.\n")
              .Append("- Use the LED ids RGB.NET uses for the device, like `Keyboard_Escape` or `Mouse1`. Don't invent ids.\n")
              .Append("- You have no tool to check or draw the layout, the `rgbnet-layout` commands in the guide are not available. Work out positions step by step instead of guessing, ")
              .Append("and say below the code block what you assumed or estimated, like sizes you measured from a photo.\n\n");

        if (document != null)
        {
            prompt.Append("## The layout\n");
            if (document.Layout?.Type is { } type and not RGBDeviceType.None)
                prompt.Append("A ").Append(type).Append(" layout. ");

            prompt.Append("The editor shows it like this:\n\n```jsonc\n").Append(document.Text.TrimEnd()).Append("\n```\n\n");

            if (!document.Problems.IsEmpty)
            {
                prompt.Append("## Problems the editor found\n");
                foreach (LayoutProblem problem in document.Problems)
                    prompt.Append("- ").Append(problem.Line > 0 ? $"Line {problem.Line}: " : null)
                          .Append(problem.Severity == LayoutProblemSeverity.Error ? "error: " : "warning: ").Append(problem.Message).Append('\n');

                prompt.Append('\n');
            }
        }

        // The topics of the guide are sections of the prompt
        foreach (string topic in includeGuide ? GetTopics(document?.Layout?.Type) : [])
            if (LayoutGuide.TryGetTopic(topic, out string? text))
                prompt.Append(ShiftHeadings(text.Trim())).Append("\n\n");

        return prompt.ToString().TrimEnd() + "\n";
    }

    /// <summary>
    /// Reads the layout from the answer of an AI: the code block with the layout, or the answer itself if it is the layout.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The text of the layout, <c>null</c> if the answer contains none.</returns>
    public static string? ExtractLayout(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        // The last block with a layout, answers often show a part first
        string? layout = CodeBlock().Matches(answer).Select(x => x.Groups["code"].Value.Trim())
                                    .LastOrDefault(x => x.StartsWith('{') || x.StartsWith("//", StringComparison.Ordinal) || x.StartsWith("/*", StringComparison.Ordinal));
        if (layout != null) return layout + "\n";

        string trimmed = answer.Trim();
        return trimmed.StartsWith('{') && trimmed.EndsWith('}') ? trimmed + "\n" : null;
    }

    // The format and the reference for the kind of device, both without a layout
    private static string[] GetTopics(RGBDeviceType? type)
        => type switch
        {
            null or RGBDeviceType.None => ["format", "keyboards", "devices"],
            { } t when t.HasFlag(RGBDeviceType.Keyboard) || t.HasFlag(RGBDeviceType.Keypad) => ["format", "keyboards"],
            _ => ["format", "devices"]
        };

    // The title of a topic is a section of the prompt, so its headings are one level lower
    private static string ShiftHeadings(string text) => Heading().Replace(text, "#$1");

    [GeneratedRegex(@"```[a-zA-Z]*[ \t]*\r?\n(?<code>.*?)\r?\n[ \t]*```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"^(#+ )", RegexOptions.Multiline)]
    private static partial Regex Heading();

    #endregion
}
