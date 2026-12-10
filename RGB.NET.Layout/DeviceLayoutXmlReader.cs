using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Xml;
using System.Xml.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Reads a <see cref="DeviceLayout"/> from a <see cref="XmlReader"/>.
/// </summary>
/// <remarks>
/// Elements can be in any order, unknown elements are skipped.
/// </remarks>
internal sealed class DeviceLayoutXmlReader
{
    #region Constants

    // The size of a unit if the layout does not define it
    internal const float DEFAULT_UNIT_SIZE = 19.0f;

    // Saved as JSON every level can become an object and an array, the JSON reader stops at 64
    private const int MAX_DATA_DEPTH = 16;

    #endregion

    #region Properties & Fields

    private readonly XmlReader _reader;
    private readonly IXmlLineInfo? _lineInfo;
    private readonly string? _source;

    private (int Line, int Position) CurrentPosition
        => ((_lineInfo != null) && _lineInfo.HasLineInfo()) ? (_lineInfo.LineNumber, _lineInfo.LinePosition) : (0, 0);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceLayoutXmlReader"/> class.
    /// </summary>
    /// <param name="reader">The reader to read the layout from.</param>
    /// <param name="source">The file or source name used in errors.</param>
    internal DeviceLayoutXmlReader(XmlReader reader, string? source)
    {
        this._reader = reader;
        this._lineInfo = reader as IXmlLineInfo;
        this._source = source;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the layout.
    /// </summary>
    /// <returns>The layout.</returns>
    /// <exception cref="LayoutException">The layout is invalid.</exception>
    internal DeviceLayout Read()
    {
        _reader.MoveToContent();
        if ((_reader.NodeType != XmlNodeType.Element) || (_reader.LocalName != "Device") || (_reader.NamespaceURI.Length != 0))
            throw Error($"Expected the root element 'Device' but found '{_reader.Name}'.");

        string? name = null;
        string? description = null;
        string? author = null;
        string? vendor = null;
        string? model = null;
        RGBDeviceType type = RGBDeviceType.None;
        Shape shape = Shape.Rectangle;
        float width = 0;
        float height = 0;
        float ledUnitWidth = DEFAULT_UNIT_SIZE;
        float ledUnitHeight = DEFAULT_UNIT_SIZE;
        List<LedData> leds = [];
        XElement? customData = null;

        if (StartChildren())
        {
            while (MoveToNextChild())
            {
                switch (_reader.LocalName)
                {
                    case "Name": name = _reader.ReadElementContentAsString(); break;
                    case "Description": description = _reader.ReadElementContentAsString(); break;
                    case "Author": author = _reader.ReadElementContentAsString(); break;
                    case "Vendor": vendor = _reader.ReadElementContentAsString(); break;
                    case "Model": model = _reader.ReadElementContentAsString(); break;
                    case "Type": type = ReadDeviceType(); break;
                    case "Shape": shape = ReadDeviceShape(); break;
                    case "Width": width = ReadNumber(); break;
                    case "Height": height = ReadNumber(); break;
                    case "LedUnitWidth": ledUnitWidth = ReadNumber(); break;
                    case "LedUnitHeight": ledUnitHeight = ReadNumber(); break;
                    case "Leds": ReadLeds(leds); break;
                    case "CustomData": customData = ReadCustomData(); break;
                    default: _reader.Skip(); break;
                }
            }

            _reader.ReadEndElement();
        }

        return new DeviceLayout
        {
            Source = _source,
            Name = name,
            Description = description,
            Author = author,
            Vendor = vendor,
            Model = model,
            Type = type,
            Shape = shape,
            Width = width,
            Height = height,
            Unit = new Size(ledUnitWidth, ledUnitHeight),
            // The units can be defined after the LEDs, so they are resolved at the end
            Leds = ResolveLeds(leds, ledUnitWidth, ledUnitHeight),
            CustomData = customData
        };
    }

    private void ReadLeds(List<LedData> leds)
    {
        if (!StartChildren()) return;

        while (MoveToNextChild())
        {
            if (_reader.LocalName == "Led")
                leds.Add(ReadLed());
            else
                _reader.Skip();
        }

        _reader.ReadEndElement();
    }

    private LedData ReadLed()
    {
        (int line, int position) = CurrentPosition;

        string? id = _reader.GetAttribute("Id");
        if (string.IsNullOrWhiteSpace(id)) throw Error("The LED has no 'Id'.", line, position);

        LedData led = new(id, line, position);
        if (!StartChildren()) return led;

        while (MoveToNextChild())
        {
            switch (_reader.LocalName)
            {
                case "Shape": led.Shape = _reader.ReadElementContentAsString(); break;
                case "X": led.X = ReadValue(); break;
                case "Y": led.Y = ReadValue(); break;
                case "Width": led.Width = ReadValue(); break;
                case "Height": led.Height = ReadValue(); break;
                case "CustomData": led.CustomData = ReadCustomData(); break;
                default: _reader.Skip(); break;
            }
        }

        _reader.ReadEndElement();
        return led;
    }

    private ImmutableArray<LedLayout> ResolveLeds(List<LedData> leds, float ledUnitWidth, float ledUnitHeight)
    {
        ImmutableArray<LedLayout>.Builder result = ImmutableArray.CreateBuilder<LedLayout>(leds.Count);

        float lastX = 0;
        float lastY = 0;
        float lastWidth = 0;
        float lastHeight = 0;
        foreach (LedData led in leds)
        {
            float width = ResolveSize(led.Width, ledUnitWidth, "Width");
            float height = ResolveSize(led.Height, ledUnitHeight, "Height");
            float x = ResolvePosition(led.X, lastX, lastWidth, width, "X");
            float y = ResolvePosition(led.Y, lastY, lastHeight, height, "Y");

            Shape shape = Shape.Rectangle;
            string? shapeData = null;
            if (led.Shape != null)
            {
                if (!Enum.TryParse(led.Shape, true, out shape) || !Enum.IsDefined(shape))
                {
                    shape = Shape.Custom;
                    shapeData = led.Shape;
                }
            }

            result.Add(new LedLayout
            {
                Id = led.Id,
                Shape = shape,
                ShapeData = shapeData,
                X = x,
                Y = y,
                Width = width,
                Height = height,
                CustomData = led.CustomData
            });

            lastX = x;
            lastY = y;
            lastWidth = width;
            lastHeight = height;
        }

        return result.MoveToImmutable();
    }

    private float ResolvePosition(LayoutValue value, float lastPosition, float lastSize, float size, string name)
    {
        if (!LayoutValues.TryResolvePosition(value.Text, lastPosition, lastSize, size, out float result))
            throw Error($"'{value.Text}' is not a valid value for '{name}'.", value.Line, value.Position);

        return result;
    }

    private float ResolveSize(LayoutValue value, float unitSize, string name)
    {
        if (!LayoutValues.TryResolveSize(value.Text, unitSize, out float result))
            throw Error($"'{value.Text}' is not a valid value for '{name}'.", value.Line, value.Position);

        return result;
    }

    private LayoutValue ReadValue()
    {
        (int line, int position) = CurrentPosition;
        return new LayoutValue(_reader.ReadElementContentAsString(), line, position);
    }

    private float ReadNumber()
    {
        (int line, int position) = CurrentPosition;
        string name = _reader.LocalName;
        string value = _reader.ReadElementContentAsString();

        if (!LayoutValues.TryParseNumber(value, out float result))
            throw Error($"'{value}' is not a valid value for '{name}'.", line, position);

        return result;
    }

    private RGBDeviceType ReadDeviceType()
    {
        (int line, int position) = CurrentPosition;
        string value = _reader.ReadElementContentAsString();

        // Flags are written space-separated
        RGBDeviceType type = RGBDeviceType.None;
        foreach (string part in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Enum.TryParse(part, true, out RGBDeviceType flag))
                throw Error($"'{value}' is not a valid value for 'Type'.", line, position);

            type |= flag;
        }

        return type;
    }

    private Shape ReadDeviceShape()
    {
        (int line, int position) = CurrentPosition;
        string value = _reader.ReadElementContentAsString();

        if (!Enum.TryParse(value, true, out Shape shape) || !Enum.IsDefined(shape))
            throw Error($"'{value}' is not a valid value for 'Shape'.", line, position);

        return shape;
    }

    private XElement ReadCustomData()
    {
        (int line, int position) = CurrentPosition;
        XElement data = (XElement)XNode.ReadFrom(_reader);

        Stack<(XElement Element, int Depth)> elements = new([(data, 0)]);
        while (elements.TryPop(out (XElement Element, int Depth) entry))
        {
            if (entry.Depth > MAX_DATA_DEPTH) throw Error($"'CustomData' is nested deeper than {MAX_DATA_DEPTH} elements.", line, position);

            foreach (XElement child in entry.Element.Elements())
                elements.Push((child, entry.Depth + 1));
        }

        return data;
    }

    private bool StartChildren()
    {
        if (_reader.IsEmptyElement)
        {
            _reader.Read();
            return false;
        }

        _reader.ReadStartElement();
        return true;
    }

    private bool MoveToNextChild()
    {
        while (true)
        {
            switch (_reader.MoveToContent())
            {
                case XmlNodeType.Element when (_reader.NamespaceURI.Length == 0):
                    return true;

                case XmlNodeType.EndElement:
                    return false;

                case XmlNodeType.None:
                    throw Error("Unexpected end of the layout.");

                default:
                    _reader.Skip();
                    break;
            }
        }
    }

    private LayoutException Error(string message)
    {
        (int line, int position) = CurrentPosition;
        return Error(message, line, position);
    }

    private LayoutException Error(string message, int line, int position) => new(new LayoutError(message, _source, line, position));

    #endregion

    private readonly record struct LayoutValue(string Text, int Line, int Position);

    private sealed class LedData(string id, int line, int position)
    {
        public string Id { get; } = id;
        public string? Shape { get; set; }
        public LayoutValue X { get; set; } = new(LayoutValues.DEFAULT_X, line, position);
        public LayoutValue Y { get; set; } = new(LayoutValues.DEFAULT_Y, line, position);
        public LayoutValue Width { get; set; } = new(LayoutValues.DEFAULT_SIZE, line, position);
        public LayoutValue Height { get; set; } = new(LayoutValues.DEFAULT_SIZE, line, position);
        public XElement? CustomData { get; set; }
    }
}
