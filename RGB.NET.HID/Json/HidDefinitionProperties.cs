using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using RGB.NET.Core;

namespace RGB.NET.HID;

/// <summary>
/// Represents the provider-specific properties of a device in a JSON definitions file.
/// </summary>
/// <remarks>
/// They are everything besides the vendor id, product id, type and model. A property is a string, a number, a bool or an object of strings and numbers.
/// Every property has to be read by the provider, a property it does not read is an error. That way a typo does not silently fall back to a default.
/// Errors thrown by the getters contain the line and position of the property.
/// </remarks>
public sealed class HidDefinitionProperties
{
    #region Properties & Fields

    private readonly HidDeviceDefinitionsReader _reader;
    private readonly long _deviceOffset;
    private readonly Dictionary<string, Property> _properties;

    #endregion

    #region Constructors

    internal HidDefinitionProperties(HidDeviceDefinitionsReader reader, long deviceOffset, Dictionary<string, Property> properties)
    {
        this._reader = reader;
        this._deviceOffset = deviceOffset;
        this._properties = properties;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Checks whether the device has the specified property.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns><c>true</c> if the property exists; otherwise, <c>false</c>.</returns>
    public bool Contains(string name) => _properties.ContainsKey(name);

    /// <summary>
    /// Gets the specified string property.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="HidDefinitionException">The property is missing or is not a string.</exception>
    public string GetString(string name)
    {
        Property property = Get(name);
        if (property.Type != JsonTokenType.String) throw _reader.CreateError($"'{name}' has to be a string.", property.ValueOffset);

        return property.Text;
    }

    /// <summary>
    /// Gets the specified integer property.
    /// </summary>
    /// <remarks>
    /// It is either a number or a hex string like "0x1F".
    /// </remarks>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="HidDefinitionException">The property is missing or is not an integer.</exception>
    public int GetInt32(string name)
    {
        Property property = Get(name);
        if (!HidDeviceDefinitionsReader.TryParseInteger(property.Type, property.Text, out int value))
            throw _reader.CreateError($"'{name}' has to be an integer or a hex string like \"0x1F\".", property.ValueOffset);

        return value;
    }

    /// <summary>
    /// Gets the specified integer property or the default value if the device does not have it.
    /// </summary>
    /// <remarks>
    /// It is either a number or a hex string like "0x1F".
    /// </remarks>
    /// <param name="name">The name of the property.</param>
    /// <param name="defaultValue">The value used if the property is missing.</param>
    /// <returns>The value.</returns>
    /// <exception cref="HidDefinitionException">The property is not an integer.</exception>
    public int GetInt32(string name, int defaultValue) => Contains(name) ? GetInt32(name) : defaultValue;

    /// <summary>
    /// Gets the specified bool property.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="HidDefinitionException">The property is missing or is not <c>true</c> or <c>false</c>.</exception>
    public bool GetBoolean(string name)
    {
        Property property = Get(name);
        return property.Type switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            _ => throw _reader.CreateError($"'{name}' has to be true or false.", property.ValueOffset)
        };
    }

    /// <summary>
    /// Gets the specified bool property or the default value if the device does not have it.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <param name="defaultValue">The value used if the property is missing.</param>
    /// <returns>The value.</returns>
    /// <exception cref="HidDefinitionException">The property is not <c>true</c> or <c>false</c>.</exception>
    public bool GetBoolean(string name, bool defaultValue) => Contains(name) ? GetBoolean(name) : defaultValue;

    /// <summary>
    /// Gets the specified enum property.
    /// </summary>
    /// <remarks>
    /// The value is the name of a member of the enum, numbers and combined flags are not allowed.
    /// </remarks>
    /// <typeparam name="TEnum">The type of the enum.</typeparam>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="HidDefinitionException">The property is missing or is not the name of a member of the enum.</exception>
    public TEnum GetEnum<TEnum>(string name)
        where TEnum : struct, Enum
    {
        string text = GetString(name);
        if (HidDeviceDefinitionsReader.TryParseEnum(text, out TEnum value)) return value;

        throw _reader.CreateError($"'{text}' is not a valid value of '{name}'. Valid values are: {string.Join(", ", Enum.GetNames<TEnum>())}.", _properties[name].ValueOffset);
    }

    /// <summary>
    /// Gets the value the specified string property names.
    /// </summary>
    /// <remarks>
    /// The names and their values are taken from the specified dictionary.
    /// </remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="name">The name of the property.</param>
    /// <param name="namedValues">The values by their names.</param>
    /// <returns>The value.</returns>
    /// <exception cref="HidDefinitionException">The property is missing or does not name one of the values.</exception>
    public T GetValue<T>(string name, IReadOnlyDictionary<string, T> namedValues)
    {
        ArgumentNullException.ThrowIfNull(namedValues);

        string text = GetString(name);
        if (namedValues.TryGetValue(text, out T? value)) return value;

        throw _reader.CreateError($"'{text}' is not a known value of '{name}'. Known values are: {string.Join(", ", namedValues.Keys.Order(StringComparer.Ordinal))}.",
                                  _properties[name].ValueOffset);
    }

    /// <summary>
    /// Gets the led mapping of the specified property.
    /// </summary>
    /// <remarks>
    /// <para>The property is either the name of a mapping or an object mapping the LED ids to the keys of the device:</para>
    /// <code>
    /// "ledMapping": "Keyboard"
    /// "ledMapping": { "Keyboard_Escape": 1, "Keyboard_F1": 2 }
    /// </code>
    /// <para>The LED ids are the names of <see cref="LedId"/>, the case is ignored. Every LED id and every key can only be mapped once.</para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys.</typeparam>
    /// <param name="name">The name of the property.</param>
    /// <param name="namedMappings">The mappings by their names.</param>
    /// <param name="parseKey">Parses a key of an inline mapping.</param>
    /// <returns>The frozen mapping.</returns>
    /// <exception cref="HidDefinitionException">The property is missing, does not name one of the mappings or the inline mapping is not valid.</exception>
    public LedMapping<TKey> GetMapping<TKey>(string name, IReadOnlyDictionary<string, LedMapping<TKey>> namedMappings, HidDefinitionValueParser<TKey> parseKey)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(namedMappings);
        ArgumentNullException.ThrowIfNull(parseKey);

        Property property = Get(name);
        if (property.Type == JsonTokenType.String) return GetValue(name, namedMappings);
        if (property.Entries == null)
            throw _reader.CreateError($"'{name}' has to be the name of a led mapping or an object mapping LED ids to keys.", property.ValueOffset);
        if (property.Entries.Count == 0) throw _reader.CreateError($"'{name}' has to map at least one LED.", property.ValueOffset);

        LedMapping<TKey> mapping = new();
        foreach (HidDefinitionValue entry in property.Entries)
        {
            if (!LedIdNames.Ids.TryGetValue(entry.Name, out LedId ledId)) throw _reader.CreateError($"'{entry.Name}' is not a LED id.", entry.NameOffset);
            if (mapping.Contains(ledId)) throw _reader.CreateError($"The LED id '{ledId}' is mapped more than once.", entry.NameOffset);

            if (!parseKey(entry, out TKey? key)) throw _reader.CreateError($"'{entry.Text}' is not a valid key for '{ledId}'.", entry.ValueOffset);
            if (mapping.Contains(key)) throw _reader.CreateError($"The key '{entry.Text}' is mapped more than once.", entry.ValueOffset);

            mapping.Add(ledId, key);
        }

        return mapping.Freeze();
    }

    /// <summary>
    /// Creates an error at the specified property.
    /// </summary>
    /// <remarks>
    /// If the device does not have it, the error is at the device.
    /// </remarks>
    /// <param name="name">The name of the property.</param>
    /// <param name="message">The description of the error.</param>
    /// <returns>The exception to throw.</returns>
    public HidDefinitionException CreateError(string name, string message)
    {
        if (!_properties.TryGetValue(name, out Property? property)) return _reader.CreateError(message, _deviceOffset);

        property.IsRead = true;
        return _reader.CreateError(message, property.ValueOffset);
    }

    /// <summary>
    /// Throws if a property was not read by the provider.
    /// </summary>
    internal void ThrowIfNotRead()
    {
        Property? unread = _properties.Values.Where(x => !x.IsRead).MinBy(x => x.NameOffset);
        if (unread != null) throw _reader.CreateError($"Unknown property '{unread.Name}'.", unread.NameOffset);
    }

    private Property Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!_properties.TryGetValue(name, out Property? property)) throw _reader.CreateError($"The device has no '{name}'.", _deviceOffset);

        property.IsRead = true;
        return property;
    }

    #endregion

    /// <summary>
    /// Represents a property as it is written in the file.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <param name="nameOffset">The byte offset of the name.</param>
    /// <param name="type">The type of the value, a string, a number, a bool or an object.</param>
    /// <param name="text">The string or the text of the number or bool.</param>
    /// <param name="valueOffset">The byte offset of the value.</param>
    /// <param name="entries">The values of an object.</param>
    internal sealed class Property(string name, long nameOffset, JsonTokenType type, string text, long valueOffset, IReadOnlyList<HidDefinitionValue>? entries = null)
    {
        #region Properties & Fields

        public string Name { get; } = name;
        public long NameOffset { get; } = nameOffset;
        public JsonTokenType Type { get; } = type;
        public string Text { get; } = text;
        public long ValueOffset { get; } = valueOffset;
        public IReadOnlyList<HidDefinitionValue>? Entries { get; } = entries;

        public bool IsRead { get; set; }

        #endregion
    }

    /// <summary>
    /// Holds the names of the <see cref="LedId"/>s, ignoring the case.
    /// </summary>
    /// <remarks>
    /// It is only created once a mapping is read inline.
    /// </remarks>
    private static class LedIdNames
    {
        internal static readonly FrozenDictionary<string, LedId> Ids = Enum.GetNames<LedId>()
                                                                           .Zip(Enum.GetValues<LedId>())
                                                                           .Where(x => x.Second != LedId.Invalid)
                                                                           .ToFrozenDictionary(x => x.First, x => x.Second, StringComparer.OrdinalIgnoreCase);
    }
}
