using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor;

/// <summary>
/// Provides what the editor needs of the browser, in wwwroot/js/editor.js.
/// </summary>
/// <param name="js">The JavaScript runtime.</param>
public sealed class EditorInterop(IJSRuntime js) : IObjectUrls, IAsyncDisposable
{
    #region Properties & Fields

    private Task<IJSObjectReference>? _module;

    private Task<IJSObjectReference> Module => _module ??= js.InvokeAsync<IJSObjectReference>("import", "./js/editor.js").AsTask();

    #endregion

    #region Methods

    /// <inheritdoc />
    public async ValueTask<string> CreateAsync(ReadOnlyMemory<byte> content, string type)
    {
        // Only copied if it is a part of an array
        byte[] bytes = MemoryMarshal.TryGetArray(content, out ArraySegment<byte> segment) && (segment.Offset == 0) && (segment.Count == segment.Array!.Length)
                           ? segment.Array
                           : content.ToArray();

        return await (await Module).InvokeAsync<string>("createObjectUrl", bytes, type);
    }

    /// <inheritdoc />
    public async ValueTask RevokeAsync(string url) => await (await Module).InvokeVoidAsync("revokeObjectUrl", url);

    /// <summary>
    /// Lets the browser download a text file.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="text">The content of the file.</param>
    public async ValueTask DownloadAsync(string fileName, string text) => await (await Module).InvokeVoidAsync("download", fileName, text);

    /// <summary>
    /// Asks a question the user answers with OK or Cancel.
    /// </summary>
    /// <param name="message">The question.</param>
    /// <returns><c>true</c> if it was answered with OK.</returns>
    public async ValueTask<bool> ConfirmAsync(string message) => await (await Module).InvokeAsync<bool>("confirmMessage", message);

    /// <summary>
    /// Lets the browser ask before the page is left, or stops it from asking.
    /// </summary>
    /// <param name="isEnabled"><c>true</c> to ask.</param>
    public async ValueTask WarnOnLeaveAsync(bool isEnabled) => await (await Module).InvokeVoidAsync("warnOnLeave", isEnabled);

    /// <summary>
    /// Reports pasted text that is not pasted into an input to <c>Paste(string)</c> of the target.
    /// </summary>
    /// <typeparam name="T">The type of the target.</typeparam>
    /// <param name="target">The target.</param>
    /// <returns>The attachment, <c>dispose</c> ends it.</returns>
    public async ValueTask<IJSObjectReference> AttachPasteAsync<T>(DotNetObjectReference<T> target)
        where T : class
        => await (await Module).InvokeAsync<IJSObjectReference>("attachPaste", target);

    /// <summary>
    /// Reports zooming, panning, the pointer and the size of a view to <c>Zoom</c>, <c>Pan</c>, <c>Point</c>, <c>Leave</c> and <c>Resize</c> of the target,
    /// clicks and drags to <c>Click</c>, <c>DragStart</c>, <c>DragMove</c>, <c>DragEnd</c> and <c>DragCancel</c> and the keys that edit to <c>Key</c>.
    /// </summary>
    /// <typeparam name="T">The type of the target.</typeparam>
    /// <param name="element">The element of the view.</param>
    /// <param name="target">The target.</param>
    /// <returns>The attachment, <c>dispose</c> ends it.</returns>
    public async ValueTask<IJSObjectReference> AttachViewAsync<T>(ElementReference element, DotNetObjectReference<T> target)
        where T : class
        => await (await Module).InvokeAsync<IJSObjectReference>("attachView", element, target);

    /// <summary>
    /// Lets a handle change the height of the panel below it by dragging.
    /// </summary>
    /// <param name="handle">The handle.</param>
    /// <param name="panel">The panel.</param>
    /// <returns>The attachment, <c>dispose</c> ends it.</returns>
    public async ValueTask<IJSObjectReference> AttachSplitterAsync(ElementReference handle, ElementReference panel)
        => await (await Module).InvokeAsync<IJSObjectReference>("attachSplitter", handle, panel);

    /// <summary>
    /// Copies a text to the clipboard.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><c>true</c> if it was copied, <c>false</c> if the browser did not allow it.</returns>
    public async ValueTask<bool> CopyTextAsync(string text) => await (await Module).InvokeAsync<bool>("copyText", text);

    /// <summary>
    /// Shows a text in the source editor, Monaco is loaded the first time.
    /// Typing is reported to <c>SourceChanged</c> of the target.
    /// </summary>
    /// <typeparam name="T">The type of the target.</typeparam>
    /// <param name="element">The element the editor is shown in.</param>
    /// <param name="target">The target.</param>
    /// <param name="text">The text.</param>
    /// <param name="schema">The JSON schema used for completion.</param>
    /// <param name="schemaUri">The URI of the schema.</param>
    /// <returns>The editor, with <c>setText</c>, <c>setProblems</c>, <c>reveal</c> and <c>dispose</c>.</returns>
    public async ValueTask<IJSObjectReference> AttachSourceAsync<T>(ElementReference element, DotNetObjectReference<T> target, string text, string schema, string schemaUri)
        where T : class
        => await (await Module).InvokeAsync<IJSObjectReference>("attachSource", element, target, text, schema, schemaUri);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_module != null)
            await (await _module).DisposeAsync();
    }

    #endregion
}
