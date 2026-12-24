// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.IO;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Provides the JSON schema of the layout format.
/// </summary>
public static class LayoutSchema
{
    #region Properties & Fields

    private static readonly Lazy<string> TEXT = new(Load);

    /// <summary>
    /// Gets the address layouts name as their "$schema".
    /// </summary>
    public static string Url => DeviceLayoutJsonWriter.SCHEMA_URL;

    /// <summary>
    /// Gets the JSON schema describing layout files.
    /// </summary>
    public static string Text => TEXT.Value;

    #endregion

    #region Methods

    private static string Load()
    {
        using Stream stream = typeof(LayoutSchema).Assembly.GetManifestResourceStream("DeviceLayout.v2.schema.json")
                           ?? throw new InvalidOperationException("The schema is not embedded.");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    #endregion
}
