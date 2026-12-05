using Microsoft.AspNetCore.Components;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Describes what the editor does and its keys.
/// </summary>
public partial class HelpDialog
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets what is called to close the dialog.
    /// </summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    #endregion
}
