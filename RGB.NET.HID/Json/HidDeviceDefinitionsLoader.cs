using System;
using System.IO;

namespace RGB.NET.HID;

/// <summary>
/// Loads <see cref="HidDeviceDefinitions{TData}"/> from JSON.
/// </summary>
/// <remarks>
/// <para>The file contains the devices and optionally a vendor id used for all of them:</para>
/// <code>
/// {
///   "format": 1,
///   "vendorId": "0x1234",
///   "devices": [
///     { "productId": "0x0001", "type": "Keyboard", "model": "My Keyboard", "ledMapping": "Keyboard" }
///   ]
/// }
/// </code>
/// <para>
/// Ids are integers or hex strings, the type is a single <see cref="RGB.NET.Core.RGBDeviceType"/>. Every other property of a device belongs to the provider
/// and is read by it through <see cref="HidDefinitionProperties"/>. Comments and trailing commas are allowed.
/// </para>
/// <para>
/// The format is optional, a newer one than this version of RGB.NET reads is an error. <c>$schema</c> is allowed for editors.
/// </para>
/// </remarks>
public static class HidDeviceDefinitionsLoader
{
    #region Methods

    /// <summary>
    /// Loads the definitions from the specified file.
    /// </summary>
    /// <typeparam name="TData">The type of the provider-specific data.</typeparam>
    /// <param name="path">The path to the JSON file.</param>
    /// <param name="readData">Reads the provider-specific data of a device from its properties.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The file is not valid. The error contains the file, line and position.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static HidDeviceDefinitions<TData> Load<TData>(string path, Func<HidDefinitionProperties, TData> readData)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(readData);

        return HidDeviceDefinitionsReader.Read(File.ReadAllBytes(path), path, readData);
    }

    /// <summary>
    /// Loads the definitions from the specified stream.
    /// </summary>
    /// <typeparam name="TData">The type of the provider-specific data.</typeparam>
    /// <param name="stream">The stream containing the UTF-8 encoded JSON.</param>
    /// <param name="readData">Reads the provider-specific data of a device from its properties.</param>
    /// <param name="sourceName">The file or source name used in errors.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The stream does not contain valid definitions. The error contains the line and position.</exception>
    public static HidDeviceDefinitions<TData> Load<TData>(Stream stream, Func<HidDefinitionProperties, TData> readData, string? sourceName = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(readData);

        using MemoryStream buffer = new();
        stream.CopyTo(buffer);

        return HidDeviceDefinitionsReader.Read(buffer.GetBuffer().AsMemory(0, (int)buffer.Length), sourceName, readData);
    }

    #endregion
}
