using System;
using System.Text.Json;

namespace RGB.NET.HID;

/// <summary>
/// Represents a string or number in an object property of a device in a JSON definitions file, like a key of an inline led mapping.
/// </summary>
public readonly struct HidDefinitionValue
{
    #region Properties & Fields

    /// <summary>
    /// Gets the name the value has in the object.
    /// </summary>
    internal string Name { get; }

    internal long NameOffset { get; }

    internal long ValueOffset { get; }

    private readonly JsonTokenType _type;

    /// <summary>
    /// Gets a bool indicating whether the value is a string.
    /// </summary>
    public bool IsString => _type == JsonTokenType.String;

    /// <summary>
    /// Gets a bool indicating whether the value is a number.
    /// </summary>
    public bool IsNumber => _type == JsonTokenType.Number;

    /// <summary>
    /// Gets the string or the text of the number.
    /// </summary>
    public string Text { get; }

    #endregion

    #region Constructors

    internal HidDefinitionValue(string name, long nameOffset, JsonTokenType type, string text, long valueOffset)
    {
        this.Name = name;
        this.NameOffset = nameOffset;
        this._type = type;
        this.Text = text;
        this.ValueOffset = valueOffset;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Tries to get the value as an integer.
    /// </summary>
    /// <remarks>
    /// It is either a number or a hex string like "0x1F".
    /// </remarks>
    /// <param name="value">The integer if the value is one; otherwise <c>0</c>.</param>
    /// <returns><c>true</c> if the value is an integer; otherwise, <c>false</c>.</returns>
    public bool TryGetInt32(out int value) => HidDeviceDefinitionsReader.TryParseInteger(_type, Text, out value);

    /// <summary>
    /// Tries to get the value as a member of an enum.
    /// </summary>
    /// <remarks>
    /// The value is the exact name of the member, numbers and combined flags are not allowed.
    /// </remarks>
    /// <typeparam name="TEnum">The type of the enum.</typeparam>
    /// <param name="value">The member if the value names one; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if the value names a member; otherwise, <c>false</c>.</returns>
    public bool TryGetEnum<TEnum>(out TEnum value)
        where TEnum : struct, Enum
    {
        if (IsString) return HidDeviceDefinitionsReader.TryParseEnum(Text, out value);

        value = default;
        return false;
    }

    #endregion
}
