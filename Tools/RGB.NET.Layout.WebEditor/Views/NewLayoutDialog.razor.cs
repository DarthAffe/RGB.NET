using System.Linq;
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
/// Asks for the preset, the vendor and the model of a new layout.
/// </summary>
public partial class NewLayoutDialog
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets what is called with the layout to create.
    /// </summary>
    [Parameter]
    public EventCallback<NewLayoutRequest> OnCreate { get; set; }

    /// <summary>
    /// Gets or sets what is called if no layout is created.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    private string? _preset = LayoutPresets.All.FirstOrDefault()?.Name;
    private string? _vendor;
    private string? _model;

    private LayoutPreset? Preset => (_preset != null) && LayoutPresets.TryGet(_preset, out LayoutPreset? preset) ? preset : null;

    #endregion

    #region Methods

    private async Task CreateAsync()
    {
        if (Preset is { } preset)
            await OnCreate.InvokeAsync(new NewLayoutRequest(preset, _vendor, _model));
    }

    #endregion
}
