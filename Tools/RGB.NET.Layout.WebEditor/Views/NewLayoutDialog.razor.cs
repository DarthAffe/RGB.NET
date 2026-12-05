using Microsoft.AspNetCore.Components;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Asks for the preset, the vendor and the model of a new layout.
/// </summary>
public partial class NewLayoutDialog
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets what is called with the layout to create.
    /// </summary>
    [Parameter]
    public EventCallback<NewLayoutRequest> OnCreate { get; set; }

    /// <summary>
    /// Gets or sets what is called if no layout is created.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    #endregion
}
