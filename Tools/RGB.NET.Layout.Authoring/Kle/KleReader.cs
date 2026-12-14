using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace RGB.NET.Layout.Authoring.Kle;

/// <summary>
/// Represents a value read from a KLE file, with where it starts.
/// </summary>
internal abstract class KleValue(int line, int position)
{
    public int Line { get; } = line;
    public int Position { get; } = position;
}

internal sealed class KleString(string value, int line, int position) : KleValue(line, position)
{
    public string Value { get; } = value;
}

internal sealed class KleNumber(double value, int line, int position) : KleValue(line, position)
{
    public double Value { get; } = value;
}

internal sealed class KleLiteral(bool? value, int line, int position) : KleValue(line, position)
{
    public bool? Value { get; } = value;
}

internal sealed class KleArray(ImmutableArray<KleValue> items, int line, int position) : KleValue(line, position)
{
    public ImmutableArray<KleValue> Items { get; } = items;
}

internal sealed class KleObject(ImmutableArray<KeyValuePair<string, KleValue>> properties, int line, int position) : KleValue(line, position)
{
    public ImmutableArray<KeyValuePair<string, KleValue>> Properties { get; } = properties;
}

/// <summary>
/// Represents an error in a KLE file.
/// </summary>
internal sealed class KleFormatException(string message, int line, int position) : Exception(message)
{
    public int Line { get; } = line;
    public int Position { get; } = position;
}

/// <summary>
/// Reads the files of keyboard-layout-editor.com: the downloaded JSON and the raw data, which has keys without quotes and no outer brackets.
/// </summary>
internal ref struct KleReader
{
    #region Constants

    // KLE data is only three levels deep, a deeper file is broken and would overflow the stack at some point
    private const int MAX_DEPTH = 64;

    #endregion

    #region Properties & Fields

    private readonly ReadOnlySpan<char> _text;
    private int _index;
    private int _line;
    private int _lineStart;
    private int _depth;

    #endregion

    #region Constructors

    private KleReader(ReadOnlySpan<char> text)
    {
        _text = text;
        _line = 1;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the values of a KLE file, the downloaded JSON is one array, the raw data a list of values separated by commas.
    /// </summary>
    /// <param name="text">The content of the file.</param>
    /// <returns>The values at the top level.</returns>
    /// <exception cref="KleFormatException">The text is no valid KLE data.</exception>
    public static ImmutableArray<KleValue> Read(ReadOnlySpan<char> text)
    {
        KleReader reader = new(text.Length > 0 && text[0] == '﻿' ? text[1..] : text);
        ImmutableArray<KleValue>.Builder values = ImmutableArray.CreateBuilder<KleValue>();

        reader.SkipWhitespace();
        while (reader._index < reader._text.Length)
        {
            values.Add(reader.ReadValue());
            reader.SkipWhitespace();
            if (reader._index >= reader._text.Length) break;

            reader.Expect(',');
            reader.SkipWhitespace();
        }

        if (values.Count == 0) throw new KleFormatException("The file is empty.", reader._line, 1);
        return values.ToImmutable();
    }

    private KleValue ReadValue()
    {
        (int line, int position) = (_line, Column);
        if (_index >= _text.Length) throw new KleFormatException("Expected a value, the file ends.", line, position);

        char c = _text[_index];
        if (((c == '[') || (c == '{')) && (++_depth > MAX_DEPTH)) throw new KleFormatException($"The values are nested deeper than {MAX_DEPTH} levels.", line, position);

        switch (c)
        {
            case '[':
                _index++;
                ImmutableArray<KleValue>.Builder items = ImmutableArray.CreateBuilder<KleValue>();
                while (true)
                {
                    SkipWhitespace();
                    if (TryRead(']')) return EndArray(items, line, position);

                    items.Add(ReadValue());
                    SkipWhitespace();
                    if (TryRead(']')) return EndArray(items, line, position);

                    Expect(',');
                }

            case '{':
                _index++;
                ImmutableArray<KeyValuePair<string, KleValue>>.Builder properties = ImmutableArray.CreateBuilder<KeyValuePair<string, KleValue>>();
                while (true)
                {
                    SkipWhitespace();
                    if (TryRead('}')) return EndObject(properties, line, position);

                    string name = ReadName();
                    SkipWhitespace();
                    Expect(':');
                    SkipWhitespace();
                    properties.Add(new KeyValuePair<string, KleValue>(name, ReadValue()));
                    SkipWhitespace();
                    if (TryRead('}')) return EndObject(properties, line, position);

                    Expect(',');
                }

            case '"':
                return new KleString(ReadString(), line, position);

            default:
                if ((c == '-') || (c == '+') || (c == '.') || char.IsAsciiDigit(c))
                    return new KleNumber(ReadNumber(), line, position);

                string word = ReadWord();
                return word switch
                {
                    "true" => new KleLiteral(true, line, position),
                    "false" => new KleLiteral(false, line, position),
                    "null" => new KleLiteral(null, line, position),
                    _ => throw new KleFormatException(word.Length == 0 ? $"Unexpected '{c}'." : $"Unexpected '{word}'.", line, position)
                };
        }
    }

    private KleArray EndArray(ImmutableArray<KleValue>.Builder items, int line, int position)
    {
        _depth--;
        return new KleArray(items.ToImmutable(), line, position);
    }

    private KleObject EndObject(ImmutableArray<KeyValuePair<string, KleValue>>.Builder properties, int line, int position)
    {
        _depth--;
        return new KleObject(properties.ToImmutable(), line, position);
    }

    // Quoted like JSON or a plain identifier like in the raw data
    private string ReadName()
    {
        if ((_index < _text.Length) && (_text[_index] == '"')) return ReadString();

        (int line, int position) = (_line, Column);
        string word = ReadWord();
        return word.Length > 0 ? word : throw new KleFormatException(_index < _text.Length ? $"Expected a property name, not '{_text[_index]}'." : "Expected a property name.", line, position);
    }

    private string ReadWord()
    {
        int start = _index;
        while ((_index < _text.Length) && (char.IsAsciiLetterOrDigit(_text[_index]) || (_text[_index] == '_') || (_text[_index] == '$')))
            _index++;

        return _text[start.._index].ToString();
    }

    private double ReadNumber()
    {
        (int line, int position) = (_line, Column);
        int start = _index;
        while ((_index < _text.Length) && (char.IsAsciiDigit(_text[_index]) || (_text[_index] is '-' or '+' or '.' or 'e' or 'E')))
            _index++;

        ReadOnlySpan<char> number = _text[start.._index];
        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value)
                   ? value
                   : throw new KleFormatException($"'{number}' is not a number.", line, position);
    }

    private string ReadString()
    {
        (int line, int position) = (_line, Column);
        _index++;

        StringBuilder builder = new();
        while (true)
        {
            if (_index >= _text.Length) throw new KleFormatException("The string is not closed.", line, position);

            char c = _text[_index++];
            if (c == '"') return builder.ToString();
            if (c == '\n') NewLine();

            if (c != '\\')
            {
                builder.Append(c);
                continue;
            }

            if (_index >= _text.Length) throw new KleFormatException("The string is not closed.", line, position);

            char escaped = _text[_index++];
            switch (escaped)
            {
                case 'n': builder.Append('\n'); break;
                case 't': builder.Append('\t'); break;
                case 'r': builder.Append('\r'); break;
                case 'b': builder.Append('\b'); break;
                case 'f': builder.Append('\f'); break;
                case 'u':
                    if (((_index + 4) > _text.Length) || !ushort.TryParse(_text.Slice(_index, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code))
                        throw new KleFormatException("Invalid \\u escape in a string.", _line, Column - 2);

                    builder.Append((char)code);
                    _index += 4;
                    break;

                // \" \\ \/ and anything else is the character itself
                default: builder.Append(escaped); break;
            }
        }
    }

    private void SkipWhitespace()
    {
        while (_index < _text.Length)
        {
            char c = _text[_index];
            if (c == '\n')
            {
                _index++;
                NewLine();
            }
            else if (char.IsWhiteSpace(c))
                _index++;
            else
                break;
        }
    }

    private bool TryRead(char c)
    {
        if ((_index >= _text.Length) || (_text[_index] != c)) return false;

        _index++;
        return true;
    }

    private void Expect(char c)
    {
        if (TryRead(c)) return;

        throw new KleFormatException(_index < _text.Length ? $"Expected '{c}', not '{_text[_index]}'." : $"Expected '{c}', the file ends.", _line, Column);
    }

    private void NewLine()
    {
        _line++;
        _lineStart = _index;
    }

    private int Column => (_index - _lineStart) + 1;

    #endregion
}
