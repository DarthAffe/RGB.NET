using System;
using System.Globalization;
using RGB.NET.Core;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the part of a layout that is shown: where the view is and how far it is zoomed.
/// </summary>
/// <remarks>
/// The view is measured in CSS pixels, the layout in mm.
/// </remarks>
public sealed class Viewport
{
    #region Constants

    /// <summary>
    /// Gets the pixels per mm of the real size, on a screen of 96 dpi.
    /// </summary>
    public const double ACTUAL_SIZE = 96 / 25.4;

    /// <summary>
    /// Gets the smallest pixels per mm.
    /// </summary>
    public const double MIN_SCALE = 0.05;

    /// <summary>
    /// Gets the largest pixels per mm.
    /// </summary>
    public const double MAX_SCALE = 200;

    // Space around a fitted layout in px
    private const double MARGIN = 24;

    #endregion

    #region Properties & Fields

    private Rectangle? _fitted;

    /// <summary>
    /// Gets the width of the view in px.
    /// </summary>
    public double Width { get; private set; }

    /// <summary>
    /// Gets the height of the view in px.
    /// </summary>
    public double Height { get; private set; }

    /// <summary>
    /// Gets the pixels per mm.
    /// </summary>
    public double Scale { get; private set; } = ACTUAL_SIZE;

    /// <summary>
    /// Gets the zoom, 1 is the real size.
    /// </summary>
    public double Zoom => Scale / ACTUAL_SIZE;

    /// <summary>
    /// Gets the position in mm at the left of the view.
    /// </summary>
    public double Left { get; private set; }

    /// <summary>
    /// Gets the position in mm at the top of the view.
    /// </summary>
    public double Top { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the view was placed by fitting, zooming or panning.
    /// </summary>
    public bool IsPlaced { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the view follows its size to keep the fitted area in view. Zooming or panning stops that.
    /// </summary>
    public bool IsFitted => _fitted != null;

    /// <summary>
    /// Gets the viewBox of the SVG showing the view.
    /// </summary>
    public string ViewBox => string.Create(CultureInfo.InvariantCulture, $"{Left:0.####} {Top:0.####} {Math.Max(Width, 1) / Scale:0.####} {Math.Max(Height, 1) / Scale:0.####}");

    private bool HasSize => (Width > 0) && (Height > 0);

    #endregion

    #region Methods

    /// <summary>
    /// Sets the size of the view.
    /// </summary>
    /// <param name="width">The width in px.</param>
    /// <param name="height">The height in px.</param>
    public void Resize(double width, double height)
    {
        Width = Math.Max(width, 0);
        Height = Math.Max(height, 0);

        if (_fitted is { } area)
            Fit(area);
    }

    /// <summary>
    /// Zooms and pans so the area is in the middle of the view and as large as possible.
    /// </summary>
    /// <param name="area">The area in mm.</param>
    public void Fit(Rectangle area)
    {
        _fitted = area;
        IsPlaced = true;
        if (!HasSize) return;

        Scale = GetFittingScale(area);
        Center(area);
    }

    /// <summary>
    /// Zooms and keeps the position under the specified point where it is.
    /// </summary>
    /// <param name="factor">The factor to zoom by, larger than 1 zooms in.</param>
    /// <param name="x">The horizontal position in the view in px.</param>
    /// <param name="y">The vertical position in the view in px.</param>
    public void ZoomAt(double factor, double x, double y)
    {
        if (!double.IsFinite(factor) || (factor <= 0)) return;

        (double mmX, double mmY) = ToLayout(x, y);
        Scale = Math.Clamp(Scale * factor, MIN_SCALE, MAX_SCALE);
        Left = mmX - (x / Scale);
        Top = mmY - (y / Scale);

        _fitted = null;
        IsPlaced = true;
    }

    /// <summary>
    /// Zooms and keeps the middle of the view where it is.
    /// </summary>
    /// <param name="factor">The factor to zoom by, larger than 1 zooms in.</param>
    public void ZoomBy(double factor) => ZoomAt(factor, Width / 2, Height / 2);

    /// <summary>
    /// Moves the layout in the view.
    /// </summary>
    /// <param name="x">The horizontal distance in px.</param>
    /// <param name="y">The vertical distance in px.</param>
    public void Pan(double x, double y)
    {
        Left -= x / Scale;
        Top -= y / Scale;

        _fitted = null;
        IsPlaced = true;
    }

    /// <summary>
    /// Moves the view to the area if it is not completely visible. The view is zoomed out if the area does not fit.
    /// </summary>
    /// <param name="area">The area in mm.</param>
    public void Show(Rectangle area)
    {
        if (!HasSize) return;

        double right = Left + (Width / Scale);
        double bottom = Top + (Height / Scale);
        if ((area.Location.X >= Left) && (area.Location.Y >= Top)
         && ((area.Location.X + area.Size.Width) <= right) && ((area.Location.Y + area.Size.Height) <= bottom))
            return;

        Scale = Math.Min(Scale, GetFittingScale(area));
        Center(area);

        _fitted = null;
        IsPlaced = true;
    }

    /// <summary>
    /// Converts a position in the view to the layout.
    /// </summary>
    /// <param name="x">The horizontal position in the view in px.</param>
    /// <param name="y">The vertical position in the view in px.</param>
    /// <returns>The position in the layout in mm.</returns>
    public (double X, double Y) ToLayout(double x, double y) => (Left + (x / Scale), Top + (y / Scale));

    /// <summary>
    /// Converts a position in the layout to the view.
    /// </summary>
    /// <param name="x">The horizontal position in the layout in mm.</param>
    /// <param name="y">The vertical position in the layout in mm.</param>
    /// <returns>The position in the view in px.</returns>
    public (double X, double Y) ToView(double x, double y) => ((x - Left) * Scale, (y - Top) * Scale);

    private double GetFittingScale(Rectangle area)
    {
        double width = Math.Max(Width - (2 * MARGIN), 1);
        double height = Math.Max(Height - (2 * MARGIN), 1);
        return Math.Clamp(Math.Min(width / Math.Max(area.Size.Width, 0.001), height / Math.Max(area.Size.Height, 0.001)), MIN_SCALE, MAX_SCALE);
    }

    private void Center(Rectangle area)
    {
        Left = area.Center.X - (Width / Scale / 2);
        Top = area.Center.Y - (Height / Scale / 2);
    }

    #endregion
}
