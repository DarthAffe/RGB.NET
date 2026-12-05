namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows the position of the pointer in the layout.
/// </summary>
/// <remarks>
/// A component of its own, so moving the pointer only draws this again and not the layout.
/// </remarks>
public partial class PointerReadout
{
    #region Properties & Fields

    private (double X, double Y)? _position;

    #endregion

    #region Methods

    /// <summary>
    /// Shows a position.
    /// </summary>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    public void Show(double x, double y)
    {
        _position = (x, y);
        StateHasChanged();
    }

    /// <summary>
    /// Hides the position.
    /// </summary>
    public void Hide()
    {
        if (_position == null) return;

        _position = null;
        StateHasChanged();
    }

    #endregion
}
