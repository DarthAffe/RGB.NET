using System;
using System.Collections.Generic;
using System.Threading;

namespace RGB.NET.Devices.OpenRGB;

/// <summary>
/// Represents the connection of the provider to one OpenRGB server.
/// </summary>
/// <remarks>
/// The controllers are only changed while the provider enumerates.
/// </remarks>
internal sealed class OpenRGBServer
{
    #region Properties & Fields

    /// <summary>
    /// Gets the definition of the server.
    /// </summary>
    public OpenRGBServerDefinition Definition { get; }

    /// <summary>
    /// Gets the key the server is known by in the ids of its devices.
    /// </summary>
    public string Key => Definition.Key;

    /// <summary>
    /// Gets the group of the update-loop writing the devices of the server.
    /// </summary>
    public int Group { get; }

    /// <summary>
    /// Gets or sets the client connected to the server, <c>null</c> while it is not connected.
    /// </summary>
    public OpenRGBClient? Client
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets or sets the controllers of the server by their key.
    /// </summary>
    public Dictionary<string, OpenRGBController> ControllersByKey { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the controllers of the server.
    /// </summary>
    public OpenRGBController[] Controllers
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    } = [];

    /// <summary>
    /// Gets the indices of the controllers that failed to be read, so they are logged once.
    /// </summary>
    public HashSet<int> FailedControllers { get; } = [];

    /// <summary>
    /// Gets the keys of the controllers that reported control characters, so they are logged once.
    /// </summary>
    public HashSet<string> GarbledControllers { get; } = new(StringComparer.Ordinal);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBServer"/> class.
    /// </summary>
    /// <param name="definition">The definition of the server.</param>
    /// <param name="group">The group of the update-loop writing the devices of the server.</param>
    public OpenRGBServer(OpenRGBServerDefinition definition, int group)
    {
        this.Definition = definition;
        this.Group = group;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Forgets the controllers, the indices of a new connection are unknown until they are read.
    /// </summary>
    public void Reset()
    {
        InvalidateIndices();

        Controllers = [];
        ControllersByKey = new Dictionary<string, OpenRGBController>(StringComparer.Ordinal);
        FailedControllers.Clear();
        GarbledControllers.Clear();
    }

    /// <summary>
    /// Marks the indices of all controllers as unknown.
    /// </summary>
    public void InvalidateIndices()
    {
        foreach (OpenRGBController controller in Controllers)
            controller.Index = -1;
    }

    #endregion
}
