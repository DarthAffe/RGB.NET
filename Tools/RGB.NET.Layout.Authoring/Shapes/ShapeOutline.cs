// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Represents the path of a custom shape with its curves, to change it and write it again.
/// The points are in 0 to 1 of the size of the LED or device, or in mm while it is edited.
/// </summary>
/// <remarks>
/// Every SVG path command is read: H and V become lines, quadratic curves and arcs become cubic curves.
/// It is written with M, L, C and Z only.
/// </remarks>
public sealed class ShapeOutline
{
    #region Constants

    private const string COMMANDS = "MmLlHhVvCcSsQqTtAaZz";

    // The control points of a quarter circle as a cubic curve
    private const double CIRCLE = 0.5522847498307936;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the box from 0,0 to 1,1 as an outline.
    /// </summary>
    public static ShapeOutline Rectangle { get; } = new([
        new ShapeFigure([ShapeSegment.Line(new ShapePoint(1, 0)), ShapeSegment.Line(new ShapePoint(1, 1)), ShapeSegment.Line(new ShapePoint(0, 1)), ShapeSegment.Line(new ShapePoint(0, 0))])
    ]);

    /// <summary>
    /// Gets the ellipse in the box from 0,0 to 1,1 as an outline of four curves, starting at the top.
    /// </summary>
    public static ShapeOutline Ellipse { get; } = new([
        new ShapeFigure([
            ShapeSegment.Curve(new ShapePoint(0.5 + (CIRCLE / 2), 0), new ShapePoint(1, 0.5 - (CIRCLE / 2)), new ShapePoint(1, 0.5)),
            ShapeSegment.Curve(new ShapePoint(1, 0.5 + (CIRCLE / 2)), new ShapePoint(0.5 + (CIRCLE / 2), 1), new ShapePoint(0.5, 1)),
            ShapeSegment.Curve(new ShapePoint(0.5 - (CIRCLE / 2), 1), new ShapePoint(0, 0.5 + (CIRCLE / 2)), new ShapePoint(0, 0.5)),
            ShapeSegment.Curve(new ShapePoint(0, 0.5 - (CIRCLE / 2)), new ShapePoint(0.5 - (CIRCLE / 2), 0), new ShapePoint(0.5, 0))
        ])
    ]);

    /// <summary>
    /// Gets the closed figures of the outline.
    /// </summary>
    public ImmutableArray<ShapeFigure> Figures { get; }

    /// <summary>
    /// Gets the area the outline covers, with the bulges of its curves. Empty at 0,0 if it has no figures.
    /// </summary>
    public ShapeBounds Bounds
    {
        get
        {
            if (Figures.IsEmpty) return default;

            ShapeBounds bounds = Figures[0].Bounds;
            for (int i = 1; i < Figures.Length; i++)
                bounds = bounds.Include(Figures[i].Bounds);

            return bounds;
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ShapeOutline"/> class.
    /// </summary>
    /// <param name="figures">The figures.</param>
    public ShapeOutline(IEnumerable<ShapeFigure> figures)
    {
        ArgumentNullException.ThrowIfNull(figures);

        Figures = [.. figures];
    }

    #endregion

    #region Methods

    /// <summary>
    /// Tries to parse the specified path data.
    /// </summary>
    /// <param name="data">The path data, like "M0,0 L1,0 C1,0.5 0.5,1 0,1 Z".</param>
    /// <param name="outline">The outline if the data is valid; otherwise <c>null</c>.</param>
    /// <param name="error">What is wrong with the data if it is invalid; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if the data is a valid path; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string data, [NotNullWhen(true)] out ShapeOutline? outline, [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(data);

        outline = null;
        error = new Parser(data).Parse(out ImmutableArray<ShapeFigure> figures);
        if (error != null) return false;

        outline = new ShapeOutline(figures);
        return true;
    }

    /// <summary>
    /// Parses the specified path data.
    /// </summary>
    /// <param name="data">The path data, like "M0,0 L1,0 C1,0.5 0.5,1 0,1 Z".</param>
    /// <returns>The outline.</returns>
    /// <exception cref="FormatException">The data is no valid path.</exception>
    public static ShapeOutline Parse(string data) => TryParse(data, out ShapeOutline? outline, out string? error) ? outline : throw new FormatException(error);

    /// <summary>
    /// Scales and moves every point: x becomes x * <paramref name="scaleX"/> + <paramref name="offsetX"/>.
    /// Used to get from 0 to 1 of a box to mm and back.
    /// </summary>
    /// <param name="scaleX">The horizontal factor.</param>
    /// <param name="scaleY">The vertical factor.</param>
    /// <param name="offsetX">The horizontal distance.</param>
    /// <param name="offsetY">The vertical distance.</param>
    /// <returns>The changed outline.</returns>
    public ShapeOutline Transform(double scaleX, double scaleY, double offsetX, double offsetY)
        => new(Figures.Select(x => x.Transform(point => new ShapePoint((point.X * scaleX) + offsetX, (point.Y * scaleY) + offsetY))));

    /// <summary>
    /// Gets the outline as points in a box, like the path of a LED from its outline in mm.
    /// The box covers the outline and is rounded to 0.01 mm, the points are in 0 to 1 of it.
    /// </summary>
    /// <returns>The box and the outline in it, <c>null</c> if the outline has no width or no height.</returns>
    public ShapeFit? FitToBounds()
    {
        ShapeBounds bounds = Bounds;

        // Rounded first, so a float sum like 12.299999 does not become 12.29
        double left = Math.Floor(Math.Round(bounds.X * 100, 6)) / 100;
        double top = Math.Floor(Math.Round(bounds.Y * 100, 6)) / 100;
        double width = Math.Round((Math.Ceiling(Math.Round(bounds.Right * 100, 6)) / 100) - left, 2);
        double height = Math.Round((Math.Ceiling(Math.Round(bounds.Bottom * 100, 6)) / 100) - top, 2);
        if ((width <= 0) || (height <= 0)) return null;

        return new ShapeFit(new ShapeBounds(left, top, width, height), Transform(1 / width, 1 / height, -left / width, -top / height));
    }

    /// <summary>
    /// Gets the figures as points, curves become lines.
    /// </summary>
    /// <param name="curveSegments">The number of lines a curve becomes.</param>
    /// <returns>The points of the figures.</returns>
    public ImmutableArray<ImmutableArray<ShapePoint>> Flatten(int curveSegments) => [.. Figures.Select(x => x.Flatten(curveSegments))];

    /// <summary>
    /// Writes the outline as SVG path data with M, L, C and Z, the numbers rounded to 4 decimals.
    /// </summary>
    /// <returns>The path data.</returns>
    public override string ToString()
    {
        StringBuilder builder = new();
        foreach (ShapeFigure figure in Figures)
        {
            if (builder.Length > 0) builder.Append(' ');

            builder.Append('M');
            Append(builder, figure.Start);
            for (int i = 0; i < figure.Segments.Length; i++)
            {
                ShapeSegment segment = figure.Segments[i];

                // The line back to the start is the Z
                if (!segment.IsCurve && (i == (figure.Segments.Length - 1))) break;

                if (segment.IsCurve)
                {
                    builder.Append(" C");
                    Append(builder, segment.Control1);
                    builder.Append(' ');
                    Append(builder, segment.Control2);
                    builder.Append(' ');
                }
                else
                    builder.Append(" L");

                Append(builder, segment.End);
            }

            builder.Append(" Z");
        }

        return builder.ToString();
    }

    private static void Append(StringBuilder builder, ShapePoint point)
    {
        builder.Append(Format(point.X));
        builder.Append(',');
        builder.Append(Format(point.Y));
    }

    private static string Format(double value)
    {
        string text = Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    #endregion

    private ref struct Parser(string data)
    {
        #region Properties & Fields

        private readonly string _data = data;
        private int _index;

        private readonly ImmutableArray<ShapeFigure>.Builder _figures = ImmutableArray.CreateBuilder<ShapeFigure>();
        private List<ShapeSegment> _segments = [];
        private bool _isOpen;
        private ShapePoint _current;
        private ShapePoint _start;

        // The second control point of the last curve, reflected by S and T
        private ShapePoint? _lastCubic;
        private ShapePoint? _lastQuadratic;

        #endregion

        #region Methods

        public string? Parse(out ImmutableArray<ShapeFigure> figures)
        {
            figures = [];

            SkipSeparators();
            if (_index >= _data.Length) return "The shape data is empty.";
            if ((_data[_index] != 'M') && (_data[_index] != 'm')) return $"The shape data has to start with 'M', not '{_data[_index]}'.";

            char command = ' ';
            while (true)
            {
                SkipSeparators();
                if (_index >= _data.Length) break;

                int commandIndex = _index;
                char c = _data[_index];
                if (char.IsLetter(c))
                {
                    if (!COMMANDS.Contains(c)) return $"The shape data has the unknown command '{c}' at position {_index + 1}.";

                    command = c;
                    _index++;
                }
                else if ((command == 'Z') || (command == 'z'))
                    return $"The shape data has a number after '{command}' at position {_index + 1}.";

                string? error = ParseCommand(command, commandIndex);
                if (error != null) return error;

                // Numbers after a move continue as lines
                if (command == 'M') command = 'L';
                else if (command == 'm') command = 'l';
            }

            CloseFigure();
            figures = _figures.ToImmutable();
            return null;
        }

        private string? ParseCommand(char command, int commandIndex)
        {
            bool relative = char.IsLower(command);
            ShapePoint origin = relative ? _current : default;
            Span<double> values = stackalloc double[7];

            int count = char.ToUpperInvariant(command) switch
            {
                'M' or 'L' or 'T' => 2,
                'H' or 'V' => 1,
                'C' => 6,
                'S' or 'Q' => 4,
                'A' => 7,
                _ => 0
            };

            for (int i = 0; i < count; i++)
            {
                SkipSeparators();

                // The flags of an arc are a single digit and can be written without separators
                bool isFlag = (char.ToUpperInvariant(command) == 'A') && (i is 3 or 4);
                if (!(isFlag ? TryReadFlag(out values[i]) : TryReadNumber(out values[i])))
                    return $"The command '{command}' at position {commandIndex + 1} needs {count} numbers.";
            }

            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    CloseFigure();
                    _current = _start = new ShapePoint(origin.X + values[0], origin.Y + values[1]);
                    _isOpen = true;
                    break;

                case 'L': LineTo(new ShapePoint(origin.X + values[0], origin.Y + values[1])); break;
                case 'H': LineTo(new ShapePoint((relative ? _current.X : 0) + values[0], _current.Y)); break;
                case 'V': LineTo(new ShapePoint(_current.X, (relative ? _current.Y : 0) + values[0])); break;

                case 'C':
                    CubicTo(new ShapePoint(origin.X + values[0], origin.Y + values[1]), new ShapePoint(origin.X + values[2], origin.Y + values[3]),
                            new ShapePoint(origin.X + values[4], origin.Y + values[5]));
                    break;

                case 'S':
                    CubicTo(Reflect(_lastCubic), new ShapePoint(origin.X + values[0], origin.Y + values[1]), new ShapePoint(origin.X + values[2], origin.Y + values[3]));
                    break;

                case 'Q':
                    QuadraticTo(new ShapePoint(origin.X + values[0], origin.Y + values[1]), new ShapePoint(origin.X + values[2], origin.Y + values[3]));
                    break;

                case 'T':
                    QuadraticTo(Reflect(_lastQuadratic), new ShapePoint(origin.X + values[0], origin.Y + values[1]));
                    break;

                case 'A':
                    ArcTo(values[0], values[1], values[2], values[3] != 0, values[4] != 0, new ShapePoint(origin.X + values[5], origin.Y + values[6]));
                    break;

                case 'Z':
                    CloseFigure();
                    _current = _start;
                    break;
            }

            if (char.ToUpperInvariant(command) is not ('C' or 'S')) _lastCubic = null;
            if (char.ToUpperInvariant(command) is not ('Q' or 'T')) _lastQuadratic = null;

            return null;
        }

        private readonly ShapePoint Reflect(ShapePoint? control)
            => control == null ? _current : new ShapePoint((2 * _current.X) - control.Value.X, (2 * _current.Y) - control.Value.Y);

        // A figure that was closed continues at its start
        private void Open()
        {
            if (_isOpen) return;

            _start = _current;
            _isOpen = true;
        }

        private void LineTo(ShapePoint point)
        {
            Open();
            _segments.Add(ShapeSegment.Line(point));
            _current = point;
        }

        private void CubicTo(ShapePoint control1, ShapePoint control2, ShapePoint end)
        {
            Open();
            _segments.Add(ShapeSegment.Curve(control1, control2, end));
            _current = end;
            _lastCubic = control2;
        }

        // A quadratic curve is a cubic one with the control points 2/3 of the way to its control point
        private void QuadraticTo(ShapePoint control, ShapePoint end)
        {
            ShapePoint start = _current;
            CubicTo(ShapePoint.Lerp(start, control, 2.0 / 3), ShapePoint.Lerp(end, control, 2.0 / 3), end);
            _lastQuadratic = control;
        }

        // The endpoint to center conversion of the SVG specification (F.6.5), then a cubic curve for every quarter or less
        private void ArcTo(double radiusX, double radiusY, double rotation, bool largeArc, bool sweep, ShapePoint end)
        {
            ShapePoint start = _current;
            radiusX = Math.Abs(radiusX);
            radiusY = Math.Abs(radiusY);
            if ((radiusX == 0) || (radiusY == 0) || (start == end))
            {
                LineTo(end);
                return;
            }

            (double sin, double cos) = Math.SinCos(rotation * (Math.PI / 180));
            double dx = (start.X - end.X) / 2;
            double dy = (start.Y - end.Y) / 2;
            double x1 = (cos * dx) + (sin * dy);
            double y1 = (-sin * dx) + (cos * dy);

            double scale = ((x1 * x1) / (radiusX * radiusX)) + ((y1 * y1) / (radiusY * radiusY));
            if (scale > 1)
            {
                radiusX *= Math.Sqrt(scale);
                radiusY *= Math.Sqrt(scale);
            }

            double rx2 = radiusX * radiusX;
            double ry2 = radiusY * radiusY;
            double factor = Math.Sqrt(Math.Max(0, ((rx2 * ry2) - (rx2 * y1 * y1) - (ry2 * x1 * x1)) / ((rx2 * y1 * y1) + (ry2 * x1 * x1))));
            if (largeArc == sweep) factor = -factor;

            double cx1 = (factor * radiusX * y1) / radiusY;
            double cy1 = (-factor * radiusY * x1) / radiusX;
            double cx = ((cos * cx1) - (sin * cy1)) + ((start.X + end.X) / 2);
            double cy = ((sin * cx1) + (cos * cy1)) + ((start.Y + end.Y) / 2);

            double startAngle = Math.Atan2((y1 - cy1) / radiusY, (x1 - cx1) / radiusX);
            double endAngle = Math.Atan2((-y1 - cy1) / radiusY, (-x1 - cx1) / radiusX);
            double delta = endAngle - startAngle;
            if (sweep && (delta < 0)) delta += 2 * Math.PI;
            else if (!sweep && (delta > 0)) delta -= 2 * Math.PI;

            int parts = Math.Max(1, (int)Math.Ceiling((Math.Abs(delta) / (Math.PI / 2)) - 1e-9));
            double step = delta / parts;
            double handle = (4.0 / 3) * Math.Tan(step / 4);

            ShapePoint PointAt(double angle)
            {
                (double angleSin, double angleCos) = Math.SinCos(angle);
                return new ShapePoint(((cos * radiusX * angleCos) - (sin * radiusY * angleSin)) + cx, ((sin * radiusX * angleCos) + (cos * radiusY * angleSin)) + cy);
            }

            ShapePoint DerivativeAt(double angle)
            {
                (double angleSin, double angleCos) = Math.SinCos(angle);
                return new ShapePoint((-cos * radiusX * angleSin) - (sin * radiusY * angleCos), (-sin * radiusX * angleSin) + (cos * radiusY * angleCos));
            }

            ShapePoint from = start;
            for (int i = 1; i <= parts; i++)
            {
                double fromAngle = startAngle + (step * (i - 1));
                double toAngle = startAngle + (step * i);
                ShapePoint to = i == parts ? end : PointAt(toAngle);
                CubicTo(from + (handle * DerivativeAt(fromAngle)), to - (handle * DerivativeAt(toAngle)), to);
                from = to;
            }
        }

        // Lines and points alone have no area, they are left out
        private void CloseFigure()
        {
            if (_isOpen && (_segments.Count > 0))
            {
                if (_segments[^1].End != _start)
                    _segments.Add(ShapeSegment.Line(_start));

                if ((_segments.Count >= 3) || _segments.Any(x => x.IsCurve))
                    _figures.Add(new ShapeFigure(_segments));
            }

            _segments = [];
            _isOpen = false;
        }

        private void SkipSeparators()
        {
            while ((_index < _data.Length) && (char.IsWhiteSpace(_data[_index]) || (_data[_index] == ',')))
                _index++;
        }

        private bool TryReadFlag(out double value)
        {
            value = 0;
            if ((_index >= _data.Length) || (_data[_index] is not ('0' or '1'))) return false;

            value = _data[_index] - '0';
            _index++;
            return true;
        }

        // A number ends at the next sign, the second dot or anything else, so "0.5.5" are two numbers
        private bool TryReadNumber(out double value)
        {
            int start = _index;
            int index = _index;
            if ((index < _data.Length) && (_data[index] is '+' or '-')) index++;

            int digits = 0;
            while ((index < _data.Length) && char.IsAsciiDigit(_data[index])) { index++; digits++; }
            if ((index < _data.Length) && (_data[index] == '.'))
            {
                index++;
                while ((index < _data.Length) && char.IsAsciiDigit(_data[index])) { index++; digits++; }
            }

            if (digits == 0)
            {
                value = 0;
                return false;
            }

            if ((index < _data.Length) && (_data[index] is 'e' or 'E'))
            {
                int exponent = index + 1;
                if ((exponent < _data.Length) && (_data[exponent] is '+' or '-')) exponent++;
                if ((exponent < _data.Length) && char.IsAsciiDigit(_data[exponent]))
                {
                    index = exponent;
                    while ((index < _data.Length) && char.IsAsciiDigit(_data[index])) index++;
                }
            }

            _index = index;
            return double.TryParse(_data.AsSpan(start, index - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        #endregion
    }
}
