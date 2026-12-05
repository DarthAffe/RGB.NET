using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shown while no layout is open: opening files, the presets and the ways to an AI and the command line.
/// </summary>
public partial class Welcome
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets what is called with chosen files.
    /// </summary>
    [Parameter]
    public EventCallback<InputFileChangeEventArgs> OnOpen { get; set; }

    /// <summary>
    /// Gets or sets what is called to paste a layout.
    /// </summary>
    [Parameter]
    public EventCallback OnPaste { get; set; }

    /// <summary>
    /// Gets or sets what is called with a layout to create.
    /// </summary>
    [Parameter]
    public EventCallback<NewLayoutRequest> OnCreate { get; set; }

    /// <summary>
    /// Gets or sets what is called to ask an AI.
    /// </summary>
    [Parameter]
    public EventCallback OnAi { get; set; }

    #endregion
}
