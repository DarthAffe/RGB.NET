// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using RGB.NET.Layout.Authoring.Kle;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Provides the guide for writing layouts, as an agent skill for AI agents and by topic.
/// </summary>
/// <remarks>
/// The skill follows the Agent Skills format: a SKILL.md with the workflow and references with the format, keyboards and other devices.
/// </remarks>
public static class LayoutGuide
{
    #region Constants

    /// <summary>
    /// The name of the skill, the directory it is exported to.
    /// </summary>
    public const string SKILL_NAME = "rgbnet-layout";

    private const string LEGENDS_MARKER = "<!-- kle-legends -->";

    // The topics with their file in the skill, the first is the skill itself
    private static readonly (string Topic, string Path)[] FILES =
    [
        ("skill", "SKILL.md"),
        ("format", "references/format.md"),
        ("keyboards", "references/keyboards.md"),
        ("devices", "references/devices.md")
    ];

    #endregion

    #region Properties & Fields

    private static readonly Lazy<ImmutableArray<LayoutGuideFile>> LOADED = new(Load);

    /// <summary>
    /// Gets the files of the skill with their paths in the skill directory.
    /// </summary>
    public static ImmutableArray<LayoutGuideFile> Files => LOADED.Value;

    /// <summary>
    /// Gets the topics of the guide: "skill" (the workflow), "format", "keyboards" and "devices".
    /// </summary>
    public static ImmutableArray<string> Topics => [.. FILES.Select(x => x.Topic)];

    #endregion

    #region Methods

    /// <summary>
    /// Gets the text of a topic, without the metadata of the skill.
    /// </summary>
    /// <param name="topic">The topic, the case is ignored.</param>
    /// <param name="text">The markdown text of the topic if it exists.</param>
    /// <returns><c>true</c> if the topic exists; otherwise, <c>false</c>.</returns>
    public static bool TryGetTopic(string topic, [NotNullWhen(true)] out string? text)
    {
        ArgumentNullException.ThrowIfNull(topic);

        LayoutGuideFile? file = Files.FirstOrDefault(x => string.Equals(x.Topic, topic, StringComparison.OrdinalIgnoreCase));
        text = file == null ? null : RemoveFrontmatter(file.Text);
        return text != null;
    }

    private static string RemoveFrontmatter(string text)
    {
        if (!text.StartsWith("---\n", StringComparison.Ordinal)) return text;

        int end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        return end < 0 ? text : text[(end + 5)..].TrimStart('\n');
    }

    private static ImmutableArray<LayoutGuideFile> Load()
        => [.. FILES.Select(x =>
        {
            string resource = "Skill." + Path.GetFileName(x.Path);
            using Stream stream = typeof(LayoutGuide).Assembly.GetManifestResourceStream(resource)
                               ?? throw new InvalidOperationException($"The guide '{resource}' is not embedded.");
            using StreamReader reader = new(stream);
            return new LayoutGuideFile(x.Topic, x.Path, reader.ReadToEnd().ReplaceLineEndings("\n").Replace(LEGENDS_MARKER, CreateLegends(), StringComparison.Ordinal));
        })];

    // The legend table of the KLE import is generated, so it is always the one the importer uses
    private static string CreateLegends()
    {
        StringBuilder text = new();
        text.Append("The legends of the table by LED id. A legend is written with its words separated by spaces, ids with more than one LED are given from left to right:\n\n```text\n");
        foreach ((ImmutableArray<string> ids, ImmutableArray<string> legends) in KleLegends.Documented)
            text.Append(string.Join(", ", ids)).Append(": ").Append(string.Join(", ", legends.Select(Quote))).Append('\n');

        return text.Append("```").ToString();
    }

    private static string Quote(string value) => $"\"{JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";

    #endregion
}
