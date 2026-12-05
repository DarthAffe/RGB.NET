using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows a value as a text that is changed when the input loses the focus or enter is pressed.
/// A text that cannot be taken stays with the reason below it.
/// </summary>
public partial class PropertyField
{
    #region Properties & Fields

    private static int _lastId;

    private readonly string _id = $"field-{Interlocked.Increment(ref _lastId)}";

    /// <summary>
    /// Gets or sets the label.
    /// </summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = "";

    /// <summary>
    /// Gets or sets the shown value.
    /// </summary>
    [Parameter]
    public string? Value { get; set; }

    /// <summary>
    /// Gets or sets the text shown without a value.
    /// </summary>
    [Parameter]
    public string? Placeholder { get; set; }

    /// <summary>
    /// Gets or sets the tooltip.
    /// </summary>
    [Parameter]
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the value cannot be changed.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the label is shown inside the field, like for x and y, instead of above it.
    /// </summary>
    [Parameter]
    public bool IsInline { get; set; }

    /// <summary>
    /// Gets or sets what takes a changed text, it returns the reason it cannot be taken or <c>null</c>.
    /// </summary>
    [Parameter, EditorRequired]
    public Func<string, string?> Commit { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called after a text was taken.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnChanged { get; set; }

    /// <summary>
    /// Gets or sets what finds the suggestions for a typed text, <c>null</c> for none.
    /// </summary>
    [Parameter]
    public Func<string, IEnumerable<Suggestion>>? Suggest { get; set; }

    // A new input shows the value, even if it is the one shown before the text was typed
    private int _version;
    private string? _shownValue;
    private string? _error;
    private ImmutableArray<Suggestion> _suggestions = [];

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (string.Equals(Value, _shownValue, StringComparison.Ordinal)) return;

        // The value was changed elsewhere, the typed text is gone
        _shownValue = Value;
        _error = null;
        UpdateSuggestions(Value ?? "");
    }

    private void OnInput(ChangeEventArgs e) => UpdateSuggestions(e.Value as string ?? "");

    private void UpdateSuggestions(string text)
    {
        if (Suggest != null)
            _suggestions = [.. Suggest(text)];
    }

    private async Task CommitAsync(ChangeEventArgs e)
    {
        _error = Commit(e.Value as string ?? "");
        if (_error != null) return;

        _version++;
        await OnChanged.InvokeAsync(null);
    }

    #endregion
}
