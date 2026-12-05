// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Represents an outline fitted into a box, the result of <see cref="ShapeOutline.FitToBounds"/>.
/// </summary>
/// <param name="Box">The box in the units of the fitted outline, like mm.</param>
/// <param name="Path">The outline in 0 to 1 of the box.</param>
public sealed record ShapeFit(ShapeBounds Box, ShapeOutline Path);
