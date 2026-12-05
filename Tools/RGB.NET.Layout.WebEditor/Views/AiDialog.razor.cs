using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Copies the prompt for an AI chat and loads the layout from its answer.
/// </summary>
public partial class AiDialog
{
    #region Properties & Fields

    [Inject]
    private EditorInterop Interop { get; set; } = null!;

    /// <summary>
    /// Gets or sets the layout to change, <c>null</c> to create a new one.
    /// </summary>
    [Parameter]
    public LayoutDocument? Document { get; set; }

    /// <summary>
    /// Gets or sets what is called with the layout of the answer.
    /// </summary>
    [Parameter, EditorRequired]
    public EventCallback<string> OnLoad { get; set; }

    /// <summary>
    /// Gets or sets what is called to close the dialog.
    /// </summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    private string? _task;
    private string? _answer;
    private string? _copied;
    private string? _prompt;
    private string? _error;

    private string TaskPlaceholder => Document == null
                                          ? "Like: Create the layout of the Vendor K1, a TKL keyboard with ISO keys. The photo shows it from above."
                                          : "Like: The keys of the top row are 2 mm too far left, the photo shows the device. Empty to fix the problems.";

    #endregion

    #region Methods

    private async Task CopyAsync()
    {
        string prompt = AiPrompt.Create(Document, _task);
        if (await Interop.CopyTextAsync(prompt))
        {
            _prompt = null;
            _copied = $"Copied, {prompt.Length:N0} characters. Paste it into the chat.";
        }
        else
        {
            // Copied by hand then
            _prompt = prompt;
            _copied = "The browser does not allow copying, select the prompt below and copy it.";
        }
    }

    private async Task LoadAsync()
    {
        string? layout = AiPrompt.ExtractLayout(_answer ?? "");
        if (layout == null)
        {
            _error = "The answer contains no layout. It has to be in a code block starting with ```jsonc, or be the layout itself.";
            return;
        }

        _error = null;
        await OnLoad.InvokeAsync(layout);
    }

    #endregion
}
