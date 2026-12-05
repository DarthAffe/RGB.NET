using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Represents a layout to create from a preset.
/// </summary>
/// <param name="Preset">The preset.</param>
/// <param name="Vendor">The vendor of the device, the one of the preset if <c>null</c> or empty.</param>
/// <param name="Model">The model of the device, the one of the preset if <c>null</c> or empty.</param>
public sealed record NewLayoutRequest(LayoutPreset Preset, string? Vendor, string? Model);

/// <summary>
/// Asks for the preset, the vendor and the model of a new layout, the presets are shown as cards.
/// </summary>
public partial class NewLayoutForm
{
    #region Properties & Fields

    private static int _lastId;

    private readonly string _id = $"new-{Interlocked.Increment(ref _lastId)}";

    /// <summary>
    /// Gets or sets what is called with the layout to create.
    /// </summary>
    [Parameter]
    public EventCallback<NewLayoutRequest> OnCreate { get; set; }

    /// <summary>
    /// Gets or sets what is shown in front of the create button, like a cancel button.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    private string? _preset = LayoutPresets.All.FirstOrDefault()?.Name;
    private string? _vendor;
    private string? _model;

    private LayoutPreset? Preset => (_preset != null) && LayoutPresets.TryGet(_preset, out LayoutPreset? preset) ? preset : null;

    #endregion

    #region Methods

    private static string Title(LayoutPreset preset)
        => preset.Name switch
        {
            "keyboard" => "Full-size keyboard",
            "keyboard-tkl" => "TKL keyboard",
            "keyboard-60" => "60% keyboard",
            "mouse" => "Mouse",
            "strip" => "LED strip",
            "fan" => "Fan",
            "matrix" => "Matrix",
            "generic" => "Generic device",
            _ => preset.Name
        };

    private async Task CreateAsync()
    {
        if (Preset is { } preset)
            await OnCreate.InvokeAsync(new NewLayoutRequest(preset, _vendor, _model));
    }

    #endregion
}
