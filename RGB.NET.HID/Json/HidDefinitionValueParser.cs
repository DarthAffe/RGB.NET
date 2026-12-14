using System.Diagnostics.CodeAnalysis;

namespace RGB.NET.HID;

/// <summary>
/// Represents a method parsing a value of an object property in a JSON definitions file, like a key of an inline led mapping.
/// </summary>
/// <typeparam name="T">The type of the parsed value.</typeparam>
/// <param name="value">The value to parse.</param>
/// <param name="result">The parsed value if it is valid.</param>
/// <returns><c>true</c> if the value is valid; otherwise, <c>false</c>.</returns>
public delegate bool HidDefinitionValueParser<T>(HidDefinitionValue value, [MaybeNullWhen(false)] out T result);
