using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Lists the problems of a layout, a click on one selects its LED.
/// </summary>
public partial class ProblemPanel
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the shown layout.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called with a clicked problem.
    /// </summary>
    [Parameter]
    public EventCallback<LayoutProblem> OnSelect { get; set; }

    #endregion

    #region Methods

    private static string? Title(LayoutProblem problem)
        => problem.Led != null ? "Select the LED, the source shows the line" : problem.Line > 0 ? "The source shows the line" : null;

    private static string Severity(LayoutProblem problem) => problem.Severity == LayoutProblemSeverity.Error ? "error" : "warning";

    // Line and position in the JSON, imported files have their own
    private static string? Location(LayoutProblem problem) => problem.Line > 0 ? $"{problem.Line}:{problem.Position}" : null;

    #endregion
}
