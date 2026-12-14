using Microsoft.AspNetCore.Components;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Takes a pasted layout or KLE keyboard.
/// </summary>
public partial class PasteDialog
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets what is called with the pasted text.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnOpen { get; set; }

    /// <summary>
    /// Gets or sets what is called if nothing is opened.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    private string _text = string.Empty;

    #endregion
}
