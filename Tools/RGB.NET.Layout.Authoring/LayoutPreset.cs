// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using RGB.NET.Core;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents a layout to start with, like a full-size keyboard or a LED strip.
/// </summary>
public sealed class LayoutPreset
{
    #region Properties & Fields

    /// <summary>
    /// Gets the name of the preset, like "keyboard".
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the description of the preset.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the type of the device of the preset.
    /// </summary>
    public RGBDeviceType Type { get; }

    /// <summary>
    /// Gets the layout file of the preset, with comments on how to fit it to a device.
    /// </summary>
    public string Text { get; }

    #endregion

    #region Constructors

    internal LayoutPreset(string name, string text)
    {
        Name = name;
        Text = text;

        DeviceLayout layout = DeviceLayoutSerializer.Load(Encoding.UTF8.GetBytes(text), name, null, out _);
        Description = layout.Description ?? string.Empty;
        Type = layout.Type;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates the layout file of the preset for a device, the comments of the preset are kept.
    /// </summary>
    /// <param name="vendor">The vendor of the device. The preset has a placeholder if <c>null</c>.</param>
    /// <param name="model">The model of the device. The preset has a placeholder if <c>null</c>.</param>
    /// <returns>The layout file. Its name is the vendor and model if one of them is set, the vendor only once if the model starts with it.</returns>
    public string Create(string? vendor = null, string? model = null)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        if (vendor != null) values["vendor"] = vendor;
        if (model != null) values["model"] = model;

        string name = GetName(vendor?.Trim(), model?.Trim());
        if (name.Length > 0) values["name"] = name;

        return values.Count == 0 ? Text : Replace(values);
    }

    // Models like "Vendor K1" already name the vendor
    private static string GetName(string? vendor, string? model)
    {
        if (string.IsNullOrEmpty(vendor)) return model ?? string.Empty;
        if (string.IsNullOrEmpty(model)) return vendor;

        bool hasVendor = model.StartsWith(vendor, StringComparison.OrdinalIgnoreCase) && ((model.Length == vendor.Length) || (model[vendor.Length] == ' '));
        return hasVendor ? model : $"{vendor} {model}";
    }

    // The values are replaced in the text, so the comments stay
    private string Replace(Dictionary<string, string> values)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(Text);
        ArrayBufferWriter<byte> result = new(utf8.Length + 64);
        int position = 0;

        Utf8JsonReader reader = new(utf8, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        while (reader.Read())
        {
            if ((reader.TokenType != JsonTokenType.PropertyName) || (reader.CurrentDepth != 1)) continue;

            string property = reader.GetString()!;
            reader.Read();
            if ((reader.TokenType != JsonTokenType.String) || !values.TryGetValue(property, out string? value)) continue;

            int start = (int)reader.TokenStartIndex;
            result.Write(utf8.AsSpan(position, start - position));
            result.Write(Encoding.UTF8.GetBytes($"\"{JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\""));
            position = (int)reader.BytesConsumed;
        }

        result.Write(utf8.AsSpan(position));
        return Encoding.UTF8.GetString(result.WrittenSpan);
    }

    /// <inheritdoc />
    public override string ToString() => Name;

    #endregion
}
