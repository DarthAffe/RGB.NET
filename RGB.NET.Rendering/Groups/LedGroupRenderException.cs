using System;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents the exception thrown by the <see cref="LedGroupRenderer"/> if a group failed to render.
/// </summary>
/// <remarks>
/// The exception of the group is the inner exception.
/// </remarks>
public sealed class LedGroupRenderException : Exception
{
    #region Properties & Fields

    /// <summary>
    /// Gets the group that failed.
    /// </summary>
    public LedGroup Group { get; }

    /// <summary>
    /// Gets the brush the group was drawn with.
    /// </summary>
    public IBrush Brush { get; }

    /// <summary>
    /// Gets the number of groups that failed in the same frame.
    /// </summary>
    /// <remarks>
    /// Only the first one is reported.
    /// </remarks>
    public int FailedGroups { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LedGroupRenderException"/> class.
    /// </summary>
    /// <param name="group">The group that failed.</param>
    /// <param name="brush">The brush the group was drawn with.</param>
    /// <param name="failedGroups">The number of groups that failed in the same frame.</param>
    /// <param name="innerException">The exception of the group.</param>
    public LedGroupRenderException(LedGroup group, IBrush brush, int failedGroups, Exception innerException)
        : base(CreateMessage(group, brush, failedGroups, innerException), innerException)
    {
        this.Group = group;
        this.Brush = brush;
        this.FailedGroups = failedGroups;
    }

    #endregion

    #region Methods

    private static string CreateMessage(LedGroup group, IBrush brush, int failedGroups, Exception innerException)
    {
        string message = $"The {group.GetType().Name} with z-index {group.ZIndex} failed to render the {brush.GetType().Name}: {innerException.Message}";
        return failedGroups > 1 ? $"{message} {failedGroups - 1} more group(s) failed in the same frame." : message;
    }

    #endregion
}
