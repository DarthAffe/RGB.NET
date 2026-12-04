// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents the path of a custom shape, in the SVG path syntax where 0 to 1 spans the size of the LED or device.
/// </summary>
/// <remarks>
/// Curves and arcs are flattened into lines, which is precise enough to find overlapping LEDs.
/// </remarks>
public sealed class ShapePath
{
    #region Constants

    // Segments of a flattened curve or arc
    private const int CURVE_SEGMENTS = 16;

    private const string COMMANDS = "MmLlHhVvCcSsQqTtAaZz";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the closed figures of the path as points.
    /// </summary>
    public ImmutableArray<ImmutableArray<(double X, double Y)>> Figures { get; }

    #endregion

    #region Constructors

    private ShapePath(ImmutableArray<ImmutableArray<(double X, double Y)>> figures)
    {
        this.Figures = figures;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Tries to parse the specified path data.
    /// </summary>
    /// <param name="data">The path data, like "M0,0 L1,0 L1,1 Z".</param>
    /// <param name="path">The path if the data is valid; otherwise <c>null</c>.</param>
    /// <param name="error">What is wrong with the data if it is invalid; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if the data is a valid path; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string data, [NotNullWhen(true)] out ShapePath? path, [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(data);

        path = null;
        error = new Parser(data).Parse(out ImmutableArray<ImmutableArray<(double X, double Y)>> figures);
        if (error != null) return false;

        path = new ShapePath(figures);
        return true;
    }

    /// <summary>
    /// Checks if the specified point is inside the path, using the even-odd rule.
    /// </summary>
    /// <param name="x">The x-coordinate, 0 to 1 spans the width.</param>
    /// <param name="y">The y-coordinate, 0 to 1 spans the height.</param>
    /// <returns><c>true</c> if the point is inside; otherwise, <c>false</c>.</returns>
    public bool Contains(double x, double y)
    {
        bool inside = false;
        foreach (ImmutableArray<(double X, double Y)> figure in Figures)
            for (int i = 0, j = figure.Length - 1; i < figure.Length; j = i++)
            {
                (double x1, double y1) = figure[i];
                (double x2, double y2) = figure[j];
                if (((y1 > y) != (y2 > y)) && (x < (((x2 - x1) * (y - y1)) / (y2 - y1)) + x1))
                    inside = !inside;
            }

        return inside;
    }

    #endregion

    private ref struct Parser(string data)
    {
        #region Properties & Fields

        private readonly string _data = data;
        private int _index;

        private readonly ImmutableArray<ImmutableArray<(double X, double Y)>>.Builder _figures = ImmutableArray.CreateBuilder<ImmutableArray<(double X, double Y)>>();
        private List<(double X, double Y)> _figure = [];
        private (double X, double Y) _current;
        private (double X, double Y) _start;

        // The second control point of the last curve, reflected by S and T
        private (double X, double Y)? _lastCubic;
        private (double X, double Y)? _lastQuadratic;

        #endregion

        #region Methods

        public string? Parse(out ImmutableArray<ImmutableArray<(double X, double Y)>> figures)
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
            (double X, double Y) origin = relative ? _current : (0, 0);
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
                    _current = _start = (origin.X + values[0], origin.Y + values[1]);
                    _figure.Add(_current);
                    break;

                case 'L': LineTo((origin.X + values[0], origin.Y + values[1])); break;
                case 'H': LineTo(((relative ? _current.X : 0) + values[0], _current.Y)); break;
                case 'V': LineTo((_current.X, (relative ? _current.Y : 0) + values[0])); break;

                case 'C':
                    CubicTo((origin.X + values[0], origin.Y + values[1]), (origin.X + values[2], origin.Y + values[3]), (origin.X + values[4], origin.Y + values[5]));
                    break;

                case 'S':
                    CubicTo(Reflect(_lastCubic), (origin.X + values[0], origin.Y + values[1]), (origin.X + values[2], origin.Y + values[3]));
                    break;

                case 'Q':
                    QuadraticTo((origin.X + values[0], origin.Y + values[1]), (origin.X + values[2], origin.Y + values[3]));
                    break;

                case 'T':
                    QuadraticTo(Reflect(_lastQuadratic), (origin.X + values[0], origin.Y + values[1]));
                    break;

                case 'A':
                    ArcTo(values[0], values[1], values[2], values[3] != 0, values[4] != 0, (origin.X + values[5], origin.Y + values[6]));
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

        private readonly (double X, double Y) Reflect((double X, double Y)? control)
            => control == null ? _current : ((2 * _current.X) - control.Value.X, (2 * _current.Y) - control.Value.Y);

        private void LineTo((double X, double Y) point)
        {
            if (_figure.Count == 0) _figure.Add(_current);

            _figure.Add(point);
            _current = point;
        }

        private void CubicTo((double X, double Y) control1, (double X, double Y) control2, (double X, double Y) end)
        {
            (double X, double Y) start = _current;
            for (int i = 1; i <= CURVE_SEGMENTS; i++)
            {
                double t = (double)i / CURVE_SEGMENTS;
                double u = 1 - t;
                LineTo(((u * u * u * start.X) + (3 * u * u * t * control1.X) + (3 * u * t * t * control2.X) + (t * t * t * end.X),
                        (u * u * u * start.Y) + (3 * u * u * t * control1.Y) + (3 * u * t * t * control2.Y) + (t * t * t * end.Y)));
            }

            _lastCubic = control2;
        }

        private void QuadraticTo((double X, double Y) control, (double X, double Y) end)
        {
            (double X, double Y) start = _current;
            for (int i = 1; i <= CURVE_SEGMENTS; i++)
            {
                double t = (double)i / CURVE_SEGMENTS;
                double u = 1 - t;
                LineTo(((u * u * start.X) + (2 * u * t * control.X) + (t * t * end.X),
                        (u * u * start.Y) + (2 * u * t * control.Y) + (t * t * end.Y)));
            }

            _lastQuadratic = control;
        }

        // The endpoint to center conversion of the SVG specification (F.6.5)
        private void ArcTo(double radiusX, double radiusY, double rotation, bool largeArc, bool sweep, (double X, double Y) end)
        {
            (double X, double Y) start = _current;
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

            for (int i = 1; i <= CURVE_SEGMENTS; i++)
            {
                (double angleSin, double angleCos) = Math.SinCos(startAngle + ((delta * i) / CURVE_SEGMENTS));
                double px = radiusX * angleCos;
                double py = radiusY * angleSin;
                LineTo(i == CURVE_SEGMENTS ? end : (((cos * px) - (sin * py)) + cx, ((sin * px) + (cos * py)) + cy));
            }
        }

        private void CloseFigure()
        {
            if (_figure.Count > 2) _figures.Add([.. _figure]);
            _figure = [];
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
