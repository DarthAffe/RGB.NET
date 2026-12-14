using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Copies the prompt for an AI chat and loads the layout from its answer, after showing what it changes.
/// </summary>
public partial class AiDialog
{
    #region Constants

    private static readonly (string Label, string Text)[] NEW_TASKS =
    [
        ("From a photo", "Create the layout of the device on the photo I add, taken from above. Vendor: …, model: …, size: … mm."),
        ("From specs", "Create the layout of the device described below. Vendor: …, model: …, size: … mm. The LEDs: …"),
        ("Keyboard", "Create the layout of the keyboard on the photo I add, a … keyboard with … keys. Vendor: …, model: ….")
    ];

    private static readonly (string Label, string Text)[] FIX_TASKS =
    [
        ("Fix the problems", "Fix the problems of the layout and complete it where something is missing."),
        ("Fit to a photo", "Move and resize the LEDs so they match the photo I add, taken from above. Keep the ids."),
        ("Add missing LEDs", "Add the LEDs that are missing, the device has … LEDs: …")
    ];

    private static readonly (string Label, string Text) ISO_TASK = ("Add the ISO variant", "Add the ISO variant of the keyboard, with the ISO Enter and the key left of Z.");

    #endregion

    #region Properties & Fields

    [Inject]
    private EditorInterop Interop { get; set; } = null!;

    /// <summary>
    /// Gets or sets the shown layout, <c>null</c> if none is open.
    /// </summary>
    [Parameter]
    public LayoutDocument? Document { get; set; }

    /// <summary>
    /// Gets or sets what is called with the layout of the answer to open it as a new layout.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnOpen { get; set; }

    /// <summary>
    /// Gets or sets what is called with the layout of the answer to replace the shown one.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnReplace { get; set; }

    /// <summary>
    /// Gets or sets what is called to close the dialog.
    /// </summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    private string? _task;
    private bool _includeLayout = true;
    private bool _includeGuide = true;
    private bool _isCopied;
    private string? _copied;
    private string? _prompt;
    private string? _answer;
    private AiAnswer? _result;

    private bool HasLayout => (Document != null) && _includeLayout;

    private IEnumerable<(string Label, string Text)> Suggestions
    {
        get
        {
            if (!HasLayout) return NEW_TASKS;

            bool isKeyboard = Document?.Layout?.Type.HasFlag(RGBDeviceType.Keyboard) == true;
            bool hasIso = Document?.Layout?.Variants.ContainsKey(KeyboardLayoutType.ISO) == true;
            return isKeyboard && !hasIso ? [.. FIX_TASKS, ISO_TASK] : FIX_TASKS;
        }
    }

    private string TaskPlaceholder => HasLayout
                                          ? "Empty to fix the problems. Like: The keys of the top row are 2 mm too far left, the photo shows the device."
                                          : "Like: Create the layout of the Vendor K1, a TKL keyboard with ISO keys. The photo shows it from above.";

    #endregion

    #region Methods

    private static string Summary(AiAnswer answer)
    {
        if (answer.Layout == null) return $"Layout found, but it cannot be loaded: {Count(answer.Errors, "error")}. It opens anyway, the problems tell what is wrong.";

        string text = $"Layout found · {Count(answer.Leds, "LED")} · {Count(answer.Errors, "error")} · {Count(answer.Warnings, "warning")}";
        return answer.IsCompared ? $"{text} · {answer.Added} added, {answer.Changed} changed, {answer.Removed} removed" : text;
    }

    private static string Count(int count, string name) => count == 1 ? $"1 {name}" : $"{count} {name}s";

    private void SetTask(string task)
    {
        _task = task;
        PromptChanged();
    }

    private void PromptChanged()
    {
        _isCopied = false;
        _copied = null;
        _prompt = null;
    }

    private async Task CopyAsync()
    {
        string prompt = AiPrompt.Create(HasLayout ? Document : null, _task, _includeGuide);
        if (await Interop.CopyTextAsync(prompt))
        {
            _isCopied = true;
            _prompt = null;
            _copied = $"{prompt.Length:N0} characters, paste them into the chat.";
        }
        else
        {
            // Copied by hand then
            _isCopied = false;
            _prompt = prompt;
            _copied = "The browser does not allow copying, select the prompt below and copy it.";
        }
    }

    private void ReadAnswer() => _result = string.IsNullOrWhiteSpace(_answer) ? null : AiAnswer.Read(_answer, Document?.Layout);

    #endregion
}
