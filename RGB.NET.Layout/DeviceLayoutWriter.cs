using System;
using System.Xml;
using System.Xml.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Writes a <see cref="DeviceLayout"/> to a <see cref="XmlWriter"/>.
/// </summary>
/// <remarks>
/// Values that match the defaults of the format are left out.
/// </remarks>
internal static class DeviceLayoutWriter
{
    #region Constants

    private const string CUSTOM_DATA = "CustomData";

    #endregion

    #region Methods

    /// <summary>
    /// Writes the layout as a document.
    /// </summary>
    /// <param name="writer">The writer to write to.</param>
    /// <param name="layout">The layout to write.</param>
    internal static void Write(XmlWriter writer, DeviceLayout layout)
    {
        writer.WriteStartDocument();
        writer.WriteStartElement("Device");

        WriteString(writer, "Name", layout.Name);
        WriteString(writer, "Description", layout.Description);
        WriteString(writer, "Author", layout.Author);
        // Flags are written space-separated
        writer.WriteElementString("Type", layout.Type.ToString().Replace(", ", " ", StringComparison.Ordinal));
        WriteString(writer, "Vendor", layout.Vendor);
        WriteString(writer, "Model", layout.Model);
        if (layout.Shape != Shape.Rectangle)
            writer.WriteElementString("Shape", layout.Shape.ToString());
        writer.WriteElementString("Width", LayoutValues.Format(layout.Width));
        writer.WriteElementString("Height", LayoutValues.Format(layout.Height));
        if (!layout.Unit.Width.Equals(DeviceLayoutXmlReader.DEFAULT_UNIT_SIZE))
            writer.WriteElementString("LedUnitWidth", LayoutValues.Format(layout.Unit.Width));
        if (!layout.Unit.Height.Equals(DeviceLayoutXmlReader.DEFAULT_UNIT_SIZE))
            writer.WriteElementString("LedUnitHeight", LayoutValues.Format(layout.Unit.Height));

        writer.WriteStartElement("Leds");

        float lastX = 0;
        float lastY = 0;
        float lastWidth = 0;
        float lastHeight = 0;
        foreach (LedLayout led in layout.Leds)
        {
            // The next LED is relative to the position the reader gets, not the one in the layout
            (lastX, lastY) = WriteLed(writer, led, layout, lastX, lastY, lastWidth, lastHeight);
            lastWidth = led.Width;
            lastHeight = led.Height;
        }

        writer.WriteEndElement();

        WriteCustomData(writer, layout.CustomData);

        writer.WriteEndElement();
        writer.WriteEndDocument();
    }

    private static (float X, float Y) WriteLed(XmlWriter writer, LedLayout led, DeviceLayout layout, float lastX, float lastY, float lastWidth, float lastHeight)
    {
        writer.WriteStartElement("Led");
        writer.WriteAttributeString("Id", led.Id);

        if (led.Shape == Shape.Custom)
            writer.WriteElementString("Shape", led.ShapeData ?? nameof(Shape.Custom));
        else if (led.Shape != Shape.Rectangle)
            writer.WriteElementString("Shape", led.Shape.ToString());

        WriteValue(writer, "X", LayoutValues.DescribePosition(null, led.X, lastX, lastWidth, led.Width, out float x), LayoutValues.DEFAULT_X);
        WriteValue(writer, "Y", LayoutValues.DescribePosition(null, led.Y, lastY, lastHeight, led.Height, out float y), LayoutValues.DEFAULT_Y);
        WriteValue(writer, "Width", LayoutValues.DescribeSize(null, led.Width, layout.Unit.Width), LayoutValues.DEFAULT_SIZE);
        WriteValue(writer, "Height", LayoutValues.DescribeSize(null, led.Height, layout.Unit.Height), LayoutValues.DEFAULT_SIZE);

        WriteCustomData(writer, led.CustomData);

        writer.WriteEndElement();
        return (x, y);
    }

    private static void WriteString(XmlWriter writer, string name, string? value)
    {
        if (value != null)
            writer.WriteElementString(name, value);
    }

    private static void WriteValue(XmlWriter writer, string name, string value, string defaultValue)
    {
        if (value != defaultValue)
            writer.WriteElementString(name, value);
    }

    private static void WriteCustomData(XmlWriter writer, object? data)
    {
        if (data == null) return;
        if (data is not XElement customData) throw new NotSupportedException($"Custom data of the type '{data.GetType().Name}' cannot be saved as XML.");

        // The reader only knows 'CustomData', so an element with another name is written with its content renamed
        if (customData.Name != CUSTOM_DATA)
            customData = new XElement(CUSTOM_DATA, customData.Attributes(), customData.Nodes());

        customData.WriteTo(writer);
    }

    #endregion
}
