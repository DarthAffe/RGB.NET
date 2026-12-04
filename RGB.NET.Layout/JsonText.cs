using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace RGB.NET.Layout;

/// <summary>
/// Represents a JSON value that is formatted for people to read.
/// </summary>
/// <remarks>
/// A value is written on one line as long as it fits, an array of short values is filled into lines like text.
/// </remarks>
internal abstract class JsonText
{
    #region Constants

    private const int MAX_LINE_LENGTH = 120;
    private const int INDENT = 2;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets a value indicating whether the value is always written over several lines, one element per line.
    /// </summary>
    public bool IsExpanded { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a string value.
    /// </summary>
    /// <param name="value">The string.</param>
    /// <returns>The value.</returns>
    public static JsonTextValue String(string value) => new(Quote(value));

    /// <summary>
    /// Creates a number value that is read back as the same float.
    /// </summary>
    /// <param name="value">The finite number.</param>
    /// <returns>The value.</returns>
    public static JsonTextValue Number(float value) => new(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Creates a value from JSON text that is written as it is.
    /// </summary>
    /// <param name="json">The JSON text of a number, true, false or null.</param>
    /// <returns>The value.</returns>
    public static JsonTextValue Raw(string json) => new(json);

    /// <summary>
    /// Converts a <see cref="JsonElement"/>.
    /// </summary>
    /// <param name="element">The element to convert.</param>
    /// <returns>The value.</returns>
    public static JsonText From(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                JsonTextObject obj = new();
                foreach (JsonProperty property in element.EnumerateObject())
                    obj.Add(property.Name, From(property.Value));
                return obj;

            case JsonValueKind.Array:
                JsonTextArray array = new();
                foreach (JsonElement item in element.EnumerateArray())
                    array.Add(From(item));
                return array;

            case JsonValueKind.String: return String(element.GetString()!);
            default: return Raw(element.GetRawText());
        }
    }

    /// <summary>
    /// Formats the value as a document.
    /// </summary>
    /// <returns>The JSON text, ending with a line break.</returns>
    public string Format()
    {
        StringBuilder builder = new();
        Write(builder, 0, 0, 0);
        return builder.Append('\n').ToString();
    }

    /// <summary>
    /// Writes the value.
    /// </summary>
    /// <param name="builder">The builder to write to.</param>
    /// <param name="indent">The indent of the line the value starts on.</param>
    /// <param name="column">The column the value starts at.</param>
    /// <param name="suffixLength">The number of characters that follow the value on its last line, like a comma.</param>
    protected abstract void Write(StringBuilder builder, int indent, int column, int suffixLength);

    /// <summary>
    /// Gets the value written on one line.
    /// </summary>
    /// <returns>The value on one line or <c>null</c> if it or a value in it is expanded.</returns>
    protected internal abstract string? GetLine();

    /// <summary>
    /// Writes the value on one line if it fits.
    /// </summary>
    /// <returns><c>true</c> if the value was written; otherwise, <c>false</c>.</returns>
    protected bool TryWriteLine(StringBuilder builder, int column, int suffixLength)
    {
        string? line = IsExpanded ? null : GetLine();
        if ((line == null) || ((column + line.Length + suffixLength) > MAX_LINE_LENGTH)) return false;

        builder.Append(line);
        return true;
    }

    protected static void WriteChild(StringBuilder builder, JsonText child, int indent, int column, int suffixLength)
        => child.Write(builder, indent, column, suffixLength);

    protected static StringBuilder AppendIndent(StringBuilder builder, int indent) => builder.Append(' ', indent + INDENT);

    protected static int ChildIndent(int indent) => indent + INDENT;

    protected static bool Fits(int length) => length <= MAX_LINE_LENGTH;

    protected static string Quote(string value) => $"\"{JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";

    #endregion
}

/// <summary>
/// Represents a string, number, boolean or null.
/// </summary>
internal sealed class JsonTextValue(string json) : JsonText
{
    #region Methods

    protected override void Write(StringBuilder builder, int indent, int column, int suffixLength) => builder.Append(json);

    protected internal override string GetLine() => json;

    #endregion
}

/// <summary>
/// Represents an object, the properties are written in the order they are added.
/// </summary>
internal sealed class JsonTextObject : JsonText
{
    #region Properties & Fields

    private readonly List<(string Name, JsonText Value)> _properties = [];

    /// <summary>
    /// Gets the number of properties.
    /// </summary>
    public int Count => _properties.Count;

    #endregion

    #region Methods

    /// <summary>
    /// Adds a property.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <param name="value">The value of the property.</param>
    public void Add(string name, JsonText value) => _properties.Add((name, value));

    protected override void Write(StringBuilder builder, int indent, int column, int suffixLength)
    {
        if (_properties.Count == 0)
        {
            builder.Append("{}");
            return;
        }

        if (TryWriteLine(builder, column, suffixLength)) return;

        builder.Append("{\n");
        for (int i = 0; i < _properties.Count; i++)
        {
            (string name, JsonText value) = _properties[i];
            bool isLast = i == (_properties.Count - 1);

            string key = $"{Quote(name)}: ";
            AppendIndent(builder, indent).Append(key);
            WriteChild(builder, value, ChildIndent(indent), ChildIndent(indent) + key.Length, isLast ? 0 : 1);
            builder.Append(isLast ? "\n" : ",\n");
        }

        builder.Append(' ', indent).Append('}');
    }

    protected internal override string? GetLine()
    {
        if (IsExpanded) return null;
        if (_properties.Count == 0) return "{}";

        StringBuilder builder = new("{ ");
        for (int i = 0; i < _properties.Count; i++)
        {
            string? value = _properties[i].Value.GetLine();
            if (value == null) return null;

            if (i > 0) builder.Append(", ");
            builder.Append(Quote(_properties[i].Name)).Append(": ").Append(value);
        }

        return builder.Append(" }").ToString();
    }

    #endregion
}

/// <summary>
/// Represents an array.
/// </summary>
/// <remarks>
/// If it does not fit on one line, short elements are filled into lines like text. Objects only and long elements get a line each.
/// </remarks>
internal sealed class JsonTextArray : JsonText
{
    #region Properties & Fields

    private readonly List<JsonText> _items = [];

    /// <summary>
    /// Gets the number of elements.
    /// </summary>
    public int Count => _items.Count;

    #endregion

    #region Methods

    /// <summary>
    /// Adds an element.
    /// </summary>
    /// <param name="item">The element to add.</param>
    public void Add(JsonText item) => _items.Add(item);

    protected override void Write(StringBuilder builder, int indent, int column, int suffixLength)
    {
        if (_items.Count == 0)
        {
            builder.Append("[]");
            return;
        }

        if (TryWriteLine(builder, column, suffixLength)) return;

        int childIndent = ChildIndent(indent);
        builder.Append("[\n");

        // Filled like text if every element fits on a line and they are not all objects, otherwise one element per line
        string?[] lines = new string?[_items.Count];
        bool fill = !IsExpanded && _items.Any(x => x is not JsonTextObject);
        for (int i = 0; fill && (i < _items.Count); i++)
        {
            lines[i] = _items[i].GetLine();
            fill = (lines[i] != null) && Fits(childIndent + lines[i]!.Length + 1);
        }

        if (fill)
        {
            int lineLength = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                string text = i < (_items.Count - 1) ? lines[i] + "," : lines[i]!;
                if (lineLength == 0)
                {
                    AppendIndent(builder, indent).Append(text);
                    lineLength = childIndent + text.Length;
                }
                else if (Fits(lineLength + 1 + text.Length))
                {
                    builder.Append(' ').Append(text);
                    lineLength += 1 + text.Length;
                }
                else
                {
                    AppendIndent(builder.Append('\n'), indent).Append(text);
                    lineLength = childIndent + text.Length;
                }
            }

            builder.Append('\n');
        }
        else
        {
            for (int i = 0; i < _items.Count; i++)
            {
                bool isLast = i == (_items.Count - 1);
                AppendIndent(builder, indent);
                WriteChild(builder, _items[i], childIndent, childIndent, isLast ? 0 : 1);
                builder.Append(isLast ? "\n" : ",\n");
            }
        }

        builder.Append(' ', indent).Append(']');
    }

    protected internal override string? GetLine()
    {
        if (IsExpanded) return null;
        if (_items.Count == 0) return "[]";

        StringBuilder builder = new("[ ");
        for (int i = 0; i < _items.Count; i++)
        {
            string? item = _items[i].GetLine();
            if (item == null) return null;

            if (i > 0) builder.Append(", ");
            builder.Append(item);
        }

        return builder.Append(" ]").ToString();
    }

    #endregion
}
