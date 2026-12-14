// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using RGB.NET.Core;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Writes <see cref="LayoutProblem"/>s as JSON, for tools that read them.
/// </summary>
public static class LayoutProblemJson
{
    #region Constants

    private static readonly JsonWriterOptions OPTIONS = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    #endregion

    #region Methods

    /// <summary>
    /// Writes the problems as a JSON array of objects with "file", "line", "position", "severity", "kind", "message" and,
    /// if the problem is about a LED, "led" and "variant".
    /// </summary>
    /// <param name="problems">The problems to write.</param>
    /// <returns>The JSON text.</returns>
    public static string Write(IEnumerable<LayoutProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);

        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, OPTIONS))
        {
            writer.WriteStartArray();
            foreach (LayoutProblem problem in problems)
            {
                writer.WriteStartObject();
                writer.WriteString("file", problem.Source);
                writer.WriteNumber("line", problem.Line);
                writer.WriteNumber("position", problem.Position);
                writer.WriteString("severity", problem.Severity == LayoutProblemSeverity.Error ? "error" : "warning");
                writer.WriteString("kind", JsonNamingPolicy.CamelCase.ConvertName(problem.Kind.ToString()));
                writer.WriteString("message", problem.Message);
                if (problem.Led != null) writer.WriteString("led", problem.Led);
                if (problem.Variant != KeyboardLayoutType.Unknown) writer.WriteString("variant", problem.Variant.ToString());
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    #endregion
}
