using System.Collections.Immutable;
using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Lists the LED ids that fit a typed text for an input, without a text the next free ids and the families of ids to start from.
/// </summary>
public partial class LedIdList
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the id of the list, the input names it in its list attribute.
    /// </summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = "";

    /// <summary>
    /// Gets or sets the typed text.
    /// </summary>
    [Parameter]
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets the layout as it is shown, its free and used ids are marked.
    /// </summary>
    [Parameter]
    public DeviceLayout? Layout { get; set; }

    private ImmutableArray<Suggestion> Suggestions => LedIdSuggestions.Find(Text, Layout);

    #endregion
}
