using System;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using RGB.NET.Core;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents how new LEDs are placed.
/// </summary>
public enum NewLedsKind
{
    /// <summary>
    /// One LED.
    /// </summary>
    Led,

    /// <summary>
    /// LEDs from left to right.
    /// </summary>
    Row,

    /// <summary>
    /// LEDs from top to bottom.
    /// </summary>
    Column,

    /// <summary>
    /// LEDs in the cells of a grid.
    /// </summary>
    Grid,

    /// <summary>
    /// LEDs on a circle.
    /// </summary>
    Ring
}

/// <summary>
/// Represents LEDs to add, as they are entered: lengths are texts like "12.5" or "1.5u".
/// They are written as an entry of a layout in the JSON format and read like one, so they are placed exactly like in a file.
/// </summary>
public sealed class NewLeds
{
    #region Constants

    private const string SOURCE = "New LEDs";

    // Counted up like any id, so a preview has its LEDs before an id is entered
    private const string PREVIEW_ID = "Custom1";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets how the LEDs are placed.
    /// </summary>
    public NewLedsKind Kind { get; set; } = NewLedsKind.Row;

    /// <summary>
    /// Gets or sets the id of the LED, or of the first one that is counted up, or the ids of every LED separated by commas or spaces.
    /// </summary>
    public string Ids { get; set; } = "";

    /// <summary>
    /// Gets or sets the number of LEDs counted up from the first id.
    /// </summary>
    public int Count { get; set; } = 4;

    /// <summary>
    /// Gets or sets the left of the first LED, of the first cell or the middle of the ring.
    /// </summary>
    public string X { get; set; } = "0";

    /// <summary>
    /// Gets or sets the top of the first LED, of the first cell or the middle of the ring.
    /// </summary>
    public string Y { get; set; } = "0";

    /// <summary>
    /// Gets or sets the width of the LEDs.
    /// </summary>
    public string Width { get; set; } = "1u";

    /// <summary>
    /// Gets or sets the height of the LEDs.
    /// </summary>
    public string Height { get; set; } = "1u";

    /// <summary>
    /// Gets or sets the shape of the LEDs, <see cref="Shape.Rectangle"/> or <see cref="Shape.Circle"/>.
    /// </summary>
    public Shape Shape { get; set; } = Shape.Rectangle;

    /// <summary>
    /// Gets or sets the space between the LEDs of a row or column.
    /// </summary>
    public string Gap { get; set; } = "0";

    /// <summary>
    /// Gets or sets the number of columns of a grid.
    /// </summary>
    public int Columns { get; set; } = 4;

    /// <summary>
    /// Gets or sets the number of rows of a grid.
    /// </summary>
    public int Rows { get; set; } = 4;

    /// <summary>
    /// Gets or sets the distance from one cell of a grid to the next, the size of the LEDs if empty.
    /// </summary>
    public string Pitch { get; set; } = "";

    /// <summary>
    /// Gets or sets the order the LEDs fill the cells of a grid: Rows, Columns, SnakeRows or SnakeColumns.
    /// </summary>
    public string Order { get; set; } = "Rows";

    /// <summary>
    /// Gets or sets the distance from the middle of a ring to the middle of the LEDs.
    /// </summary>
    public string Radius { get; set; } = "50";

    /// <summary>
    /// Gets or sets the angle of the first LED of a ring in degrees, 0 is at the top.
    /// </summary>
    public double Start { get; set; }

    /// <summary>
    /// Gets or sets the angle the LEDs of a ring are spread over in degrees.
    /// </summary>
    public double Span { get; set; } = 360;

    /// <summary>
    /// Gets or sets a value indicating whether the LEDs of a ring go counterclockwise.
    /// </summary>
    public bool IsCounterclockwise { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Writes the LEDs as an entry of a layout in the JSON format.
    /// </summary>
    /// <param name="error">The reason the LEDs cannot be written, <c>null</c> if they were.</param>
    /// <returns>The JSON of the entry, <c>null</c> if it cannot be written.</returns>
    public string? ToJson(out string? error)
    {
        string[] ids = Ids.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        error = ids.Length switch
        {
            0 => "Enter the id of the LED.",
            > 1 when Kind == NewLedsKind.Led => "One LED has one id, add a row to add more.",
            _ => null
        };
        if (error != null) return null;

        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            writer.WriteStartObject();

            if (Kind == NewLedsKind.Led)
            {
                writer.WriteString("id", ids[0]);
                if (!WriteLength(writer, "x", X, "x", out error) || !WriteLength(writer, "y", Y, "y", out error)) return null;
            }
            else
            {
                writer.WritePropertyName(Kind switch
                {
                    NewLedsKind.Row => "row",
                    NewLedsKind.Column => "column",
                    NewLedsKind.Grid => "grid",
                    _ => "ring"
                });

                writer.WriteStartObject();
                if (!WriteLength(writer, "x", X, "x", out error) || !WriteLength(writer, "y", Y, "y", out error)) return null;
                if (!WriteHeader(writer, out error)) return null;
                writer.WriteEndObject();

                if ((ids.Length > 1) || ((Count == 1) && (Kind != NewLedsKind.Grid)))
                {
                    writer.WriteStartArray("leds");
                    foreach (string id in ids)
                        writer.WriteStringValue(id);
                    writer.WriteEndArray();
                }
                else
                {
                    writer.WriteString("first", ids[0]);

                    // A grid without a count is filled
                    if (Kind != NewLedsKind.Grid)
                    {
                        if (Count < 1)
                        {
                            error = "The number of LEDs has to be at least 1.";
                            return null;
                        }

                        writer.WriteNumber("count", Count);
                    }
                }

                if ((Kind is NewLedsKind.Row or NewLedsKind.Column) && !WriteLength(writer, "gap", Gap, "The gap", out error, true)) return null;
            }

            if (!WriteLength(writer, "w", Width, "The width", out error) || !WriteLength(writer, "h", Height, "The height", out error)) return null;
            if (Shape != Shape.Rectangle) writer.WriteString("shape", Shape.ToString());

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Places the LEDs like a layout with the unit would.
    /// </summary>
    /// <param name="unit">The unit of the layout.</param>
    /// <param name="error">The reason the LEDs cannot be placed, <c>null</c> if they were.</param>
    /// <returns>The LEDs, empty if they cannot be placed.</returns>
    public ImmutableArray<LedLayout> Create(Size unit, out string? error)
    {
        if (ToJson(out error) is not { } entry) return [];

        string json = $$"""{ "format": 2, "unit": [{{unit.Width.ToString(CultureInfo.InvariantCulture)}}, {{unit.Height.ToString(CultureInfo.InvariantCulture)}}], "leds": [ {{entry}} ] }""";
        try
        {
            return DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)), SOURCE).Leds;
        }
        catch (LayoutException ex)
        {
            error = ex.Error.Message;
            return [];
        }
    }

    /// <summary>
    /// Places the LEDs to show where they would be added, with an id of the preview if none is entered yet.
    /// </summary>
    /// <param name="unit">The unit of the layout.</param>
    /// <returns>The LEDs, empty if they cannot be placed.</returns>
    public ImmutableArray<LedLayout> CreatePreview(Size unit)
    {
        if (!string.IsNullOrWhiteSpace(Ids)) return Create(unit, out _);

        string ids = Ids;
        try
        {
            Ids = PREVIEW_ID;
            return Create(unit, out _);
        }
        finally
        {
            Ids = ids;
        }
    }

    private bool WriteHeader(Utf8JsonWriter writer, out string? error)
    {
        error = null;
        switch (Kind)
        {
            case NewLedsKind.Grid:
                if ((Columns < 1) || (Rows < 1))
                {
                    error = "A grid needs at least 1 column and 1 row.";
                    return false;
                }

                writer.WriteNumber("columns", Columns);
                writer.WriteNumber("rows", Rows);
                if (!string.IsNullOrWhiteSpace(Pitch) && !WriteLength(writer, "pitch", Pitch, "The pitch", out error)) return false;
                writer.WriteString("order", Order);
                return true;

            case NewLedsKind.Ring:
                if (!WriteLength(writer, "radius", Radius, "The radius", out error)) return false;
                if (!double.IsFinite(Start) || !double.IsFinite(Span))
                {
                    error = "The angles have to be numbers.";
                    return false;
                }

                writer.WriteNumber("start", Start);
                writer.WriteNumber("span", Span);
                if (IsCounterclockwise) writer.WriteString("direction", "Counterclockwise");
                return true;

            default:
                return true;
        }
    }

    private static bool WriteLength(Utf8JsonWriter writer, string property, string text, string name, out string? error, bool isOptional = false)
    {
        error = null;
        if (isOptional && string.IsNullOrWhiteSpace(text)) return true;

        if (!LengthText.TryParse(text, out double value, out bool isUnits))
        {
            error = $"{(char.IsUpper(name[0]) ? name : $"'{name}'")} has to be a length in mm, like 12.5, or in units, like 1.5u.";
            return false;
        }

        writer.WritePropertyName(property);
        writer.WriteRawValue(LengthText.ToJson(value, isUnits));
        return true;
    }

    #endregion
}
